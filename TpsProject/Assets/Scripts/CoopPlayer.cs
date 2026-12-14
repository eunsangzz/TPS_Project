using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(100)] // Sample the camera after its LateUpdate.
public partial class CoopPlayer : NetworkBehaviour, IDamageable, ICombatStatsOwner
{
    public WeaponData rifle;
    public int stageReserveAmmo = 90;
    public readonly NetworkVariable<float> Health = new(100);
    public readonly NetworkVariable<float> MaxHealth = new(100);
    public readonly NetworkVariable<CombatStatsSnapshot> Stats = new();
    public CombatStatsSnapshot CombatStats => Stats.Value;
    public CoopPlayerSkills Skills { get; private set; }
    public WeaponData.Stats RifleStats => rifle.GetStats(Skills != null ? Skills.Level(PlayerSkill.RifleUpgrade) : 0);
    public void CreditKill()
    {
        if (!IsServer || !IsSpawned) return;
        var value = Stats.Value;
        value.Kills++;
        Stats.Value = value;
        Skills?.OnKill();
    }
    public void CreditAssist() { if (IsServer && IsSpawned) { var value = Stats.Value; value.Assists++; Stats.Value = value; } }
    public void CreditBossDamage(float amount)
    {
        if (!IsServer || !IsSpawned || !float.IsFinite(amount) || amount <= 0) return;
        var stats = Stats.Value;
        stats.BossDamage += amount;
        Stats.Value = stats;
    }
    public readonly NetworkVariable<int> Ammo = new();
    public readonly NetworkVariable<int> Reserve = new();
    public readonly NetworkVariable<bool> Reloading = new();
    public readonly NetworkVariable<bool> Aiming = new(false);
    public readonly NetworkVariable<bool> Dodging = new();
    public readonly NetworkVariable<double> DownDeadline = new();
    public readonly NetworkVariable<double> RescueDeadline = new();
    public readonly NetworkVariable<CoopPing> Ping = new();
    public readonly NetworkVariable<float> MoveSpeed = new(0);
    public readonly NetworkVariable<uint> ControlEpoch = new(1);
    public static CoopPlayer Local { get; private set; }
    public CoopCamera View { get; private set; }
    public int DisplayAmmo => Mathf.Max(0, Ammo.Value - pendingShots.Count);
    public float LastHitTime { get; private set; } = -100;
    public bool CanAct => IsSpawned && Health.Value > 0 && CoopMatchController.Instance != null && CoopMatchController.Instance.Fighting;
    public bool DisplayAiming => IsOwner ? LocalActive && !HandsBusy && input.AimHeld : Aiming.Value;
    public bool HandsBusy => Dodging.Value || prediction?.Dodging == true || RescueDeadline.Value > 0;
    public Vector3 PresentationPosition => prediction != null ? prediction.PresentationPosition : transform.position;
    public Vector3 PredictedPosition => prediction != null ? prediction.Position : transform.position;
    private bool LocalActive => CanAct && focused && Cursor.lockState == CursorLockMode.Locked && (View == null || !View.MenuOpen);
    private ThirdPersonInput input;
    private CharacterController controller;
    private Animator animator;
    private WeaponVFX vfx;
    private AudioSource gunAudio;
    private CoopMotorState motor;
    private CoopPrediction prediction;
    private readonly Queue<CoopInputState> serverInputs = new();
    private readonly List<CoopInputState> outgoingInputs = new(6);
    private uint processedInput, snapshotTick;
    private bool streamStarted;
    private double streamStartedAt = double.NegativeInfinity, nextSnapshotTime;
    private CoopMovementSnapshot? futureSnapshot;
    private double nextLocalShot;
    private double nextServerShot;
    private double reloadEnd;
    private double invulnerableUntil;
    private uint sequence;
    private uint lastRequest;
    private uint lastVisual;
    private bool deadAnimation;
    private bool dodgeRequested;
    private DodgeRollAnimation roll;
    private readonly HashSet<uint> pendingShots = new();
    private readonly HashSet<int> animatorParameters = new();
    private CoopInputState serverInput;
    private CoopShotRequest queuedShot;
    private bool hasQueuedShot;
    private readonly CoopShotOriginHistory shotOrigins = new();
    private double queuedAt, lastShotViewTime = double.NegativeInfinity;
    private double? shotQueryTime;
    private uint inputSequence, lastInput, visualEpoch;
    private double lastInputTime = double.NegativeInfinity;
    private double nextInputTime, nextRejectionLog;
    private bool focused = true, previousActive;
    private readonly CoopRequestBudget inputBudget = new();
    private readonly CoopRequestBudget shotBudget = new();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    public CoopInputState? TestInput { get; set; }
    public bool TestSuspendInput { get; set; }
    public double TestControlStepTime { get; private set; }
    public int TestPendingInputs => prediction?.Pending ?? 0;
    public int Corrections => prediction?.Corrections ?? 0;
    public float LastCorrection => prediction?.LastCorrection ?? 0;
    public uint TestAcknowledged => prediction?.Acknowledged ?? 0;
    public bool TestPredictionFresh => prediction?.Fresh ?? true;
    public double TestNetworkDelay { get; set; }
    public int TestDropEvery { get; set; }
    public bool TestSuspendSnapshots { get; set; }
    public CoopMovementSnapshot TestLastSnapshot { get; private set; }
    public Vector3 TestLastShotOrigin { get; private set; }
    public uint TestAcceptedShots { get; private set; }
    public string TestShotRejection { get; private set; }
    private int testPackets;
    private readonly List<(double due, CoopInputBatch batch)> testInputPackets = new();
    private readonly List<(double due, CoopMovementSnapshot snapshot)> testSnapshots = new();
#endif

    private void Awake()
    {
        Skills = GetComponent<CoopPlayerSkills>();
        input = GetComponent<ThirdPersonInput>();
        input.enabled = false;
        controller = GetComponent<CharacterController>();
        // NGO applies the spawn transform after Instantiate/Awake. Delay the native
        // controller until that transform is installed, including on remote replicas.
        controller.enabled = false;
        animator = GetComponentInChildren<Animator>();
        vfx = GetComponentInChildren<WeaponVFX>();
        if (vfx == null) vfx = gameObject.AddComponent<WeaponVFX>();
        if (animator != null)
        {
            animator.applyRootMotion = false;
            foreach (var parameter in animator.parameters) animatorParameters.Add(parameter.nameHash);
        }
    }

    public override void OnNetworkSpawn()
    {
        controller.enabled = IsServer;
        motor = CoopMovement.At(transform);
        ControlEpoch.OnValueChanged += OnControlEpoch;
        if (IsClient) Dodging.OnValueChanged += OnDodgeChanged;
        CoopMatchController.Instance.Register(this);
        if (IsServer) { Ammo.Value = RifleStats.MagazineSize; Reserve.Value = stageReserveAmmo; }
        gunAudio = gameObject.AddComponent<AudioSource>();
        gunAudio.playOnAwake = false;
        gunAudio.spatialBlend = IsOwner ? 0 : 1;
        gunAudio.maxDistance = 80;
        if (IsOwner)
        {
            if (!IsServer) prediction = new CoopPrediction(this, controller);
            Local = this;
            CombatRecordUI.Ensure(this);
            input.enabled = true;
            View = new GameObject("LocalCoopCamera").AddComponent<CoopCamera>();
            View.Initialize(this, input);
            ReadyRpc();
        }
    }

    [Rpc(SendTo.Server, RequireOwnership = true)]
    private void ReadyRpc() => CoopMatchController.Instance.MarkReady(OwnerClientId);

    private void Update()
    {
        if (!IsSpawned) return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (IsOwner && focused && Keyboard.current?.f4Key.wasPressedThisFrame == true)
            SetPositionDebug(!positionDebug);
        for (int i = 0; i < testInputPackets.Count;)
            if (testInputPackets[i].due <= Time.realtimeSinceStartupAsDouble)
            { InputRpc(testInputPackets[i].batch); testInputPackets.RemoveAt(i); } else i++;
        for (int i = 0; i < testSnapshots.Count;)
            if (testSnapshots[i].due <= Time.realtimeSinceStartupAsDouble)
            { AcceptSnapshot(testSnapshots[i].snapshot); testSnapshots.RemoveAt(i); } else i++;
#endif
        prediction?.BeforeAnimation(Time.deltaTime);
        Animate();
    }

    private void FixedUpdate()
    {
        if (!IsSpawned) return;
        if (IsOwner && View != null) SampleMovement();
        if (!IsServer) return;
        if (IsServer && Reloading.Value && NetworkManager.ServerTime.Time >= reloadEnd)
        {
            int amount = Mathf.Min(RifleStats.MagazineSize - Ammo.Value, Reserve.Value);
            Ammo.Value += amount;
            Reserve.Value -= amount;
            Reloading.Value = false;
        }
        MoveServer();
        double now = NetworkManager.ServerTime.Time;
        shotOrigins.Record(new CoopShotOriginHistory.Pose { Input = processedInput, Time = now,
            Position = transform.position, Rotation = transform.rotation, Muzzle = vfx.MuzzlePosition });
        if (hasQueuedShot)
        {
            bool waiting = CoopControl.Newer(queuedShot.InputSequence, processedInput);
            if (!waiting || Time.realtimeSinceStartupAsDouble - queuedAt > CoopLagCompensation.InputWait)
            {
                var shot = queuedShot;
                hasQueuedShot = false;
                if (waiting) AcknowledgeRpc(shot.Epoch, shot.Sequence);
                else ExecuteShot(shot);
            }
        }
        if (!IsOwner && Time.realtimeSinceStartupAsDouble >= nextSnapshotTime)
        {
            nextSnapshotTime = Math.Max(nextSnapshotTime + 1.0 / 30, Time.realtimeSinceStartupAsDouble);
            MovementSnapshotRpc(new CoopMovementSnapshot { Epoch = ControlEpoch.Value, Tick = ++snapshotTick,
                Acknowledged = processedInput, State = motor });
        }
    }

    private void LateUpdate()
    {
        if (!IsSpawned || !IsOwner || View == null) return;
        prediction?.Present();
        bool active = LocalActive;
        if (Time.unscaledTimeAsDouble >= nextInputTime || active != previousActive)
        {
            nextInputTime = Math.Max(nextInputTime + 1.0 / 30, Time.unscaledTimeAsDouble);
            FlushInputs();
        }
        previousActive = active;
        if (active && Mouse.current != null && Mouse.current.middleButton.wasPressedThisFrame)
            PingRpc(ControlEpoch.Value, View.Yaw, View.Pitch, DisplayAiming);
        if (active && input.DodgePressed) dodgeRequested = true;
        if (HandsBusy || dodgeRequested) return;
        if (active && input.ReloadPressed) ReloadRpc(ControlEpoch.Value);
        if (active && input.FireHeld && !Reloading.Value && DisplayAmmo > 0 && pendingShots.Count < 64 && Time.unscaledTimeAsDouble >= nextLocalShot)
        {
            nextLocalShot = Time.unscaledTimeAsDouble + 1 / Mathf.Max(0.01f, RifleStats.FireRate);
            uint shot = ++sequence;
            pendingShots.Add(shot);
            PlayMuzzle(View.Camera.transform.forward);
            FireRpc(new CoopShotRequest { Epoch = ControlEpoch.Value, Sequence = shot,
                InputSequence = inputSequence, ViewTime = CoopLagCompensation.ViewTime(NetworkManager),
                Yaw = Mathf.DeltaAngle(0, View.Yaw), Pitch = View.Pitch, Aim = input.AimHeld });
        }
    }

    private void SampleMovement()
    {
        bool active = LocalActive && (prediction == null || prediction.Fresh);
        var command = new CoopInputState { Move = active ? input.Move : Vector2.zero,
            Yaw = Mathf.DeltaAngle(0, View.Yaw), Pitch = View.Pitch, Active = active,
            Rescue = active && Keyboard.current != null && Keyboard.current.eKey.isPressed,
            Dodge = active && dodgeRequested,
            Sprint = active && input.SprintHeld, Aim = active && input.AimHeld };
        dodgeRequested = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (TestSuspendInput) return;
        if (TestInput.HasValue) command = TestInput.Value;
#endif
        if (prediction != null && !prediction.Fresh) command.Active = command.Sprint = command.Aim = false;
        command.Epoch = ControlEpoch.Value;
        command.Sequence = ++inputSequence;
        if (command.Sequence == 0) command.Sequence = ++inputSequence;
        if (IsServer)
        {
            var batch = new CoopInputBatch { Count = 1 }; batch[0] = command;
            InputRpc(batch); // Host uses exactly one server simulation, with no prediction body.
        }
        else
        {
            if (outgoingInputs.Count == 6) outgoingInputs.RemoveAt(0);
            outgoingInputs.Add(command);
            prediction?.Predict(command);
        }
    }

    private void FlushInputs()
    {
        if (IsServer || outgoingInputs.Count == 0) return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (TestSuspendInput) return;
#endif
        var batch = new CoopInputBatch { Count = (byte)outgoingInputs.Count };
        for (int i = 0; i < batch.Count; i++) batch[i] = outgoingInputs[i];
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (TestDropEvery > 0 && ++testPackets % TestDropEvery == 0) return;
        if (TestNetworkDelay > 0)
        {
            if (testInputPackets.Count < 64) testInputPackets.Add((Time.realtimeSinceStartupAsDouble + TestNetworkDelay, batch));
            return;
        }
#endif
        InputRpc(batch);
    }

    private void OnApplicationFocus(bool value)
    {
        focused = value;
        if (!value) { outgoingInputs.Clear(); nextInputTime = 0; }
    }

    [Rpc(SendTo.Server, RequireOwnership = true, Delivery = RpcDelivery.Unreliable)]
    private void InputRpc(CoopInputBatch batch)
    {
        double now = Time.realtimeSinceStartupAsDouble;
        if (!inputBudget.Take(now) || batch.Count == 0 || batch.Count > 6)
        { RejectControl(); return; }
        for (int i = 0; i < batch.Count; i++)
        {
            var command = batch[i];
            if (command.Epoch != ControlEpoch.Value || !command.Valid) { RejectControl(); continue; }
            // Redundant entries are expected; only new, ordered commands enter the bounded queue.
            if (!CoopControl.Newer(command.Sequence, lastInput)) continue;
            lastInput = command.Sequence;
            lastInputTime = now;
            if (!command.Active) serverInputs.Clear();
            if (serverInputs.Count == 8) serverInputs.Dequeue();
            if (double.IsNegativeInfinity(streamStartedAt)) streamStartedAt = now;
            serverInputs.Enqueue(command);
            if (IsOwner) streamStarted = true;
        }
    }

    private void RejectControl()
    {
        double now = NetworkManager.ServerTime.Time;
        if (now < nextRejectionLog) return;
        nextRejectionLog = now + 5;
        Debug.LogWarning($"[CoopControl] Rejected invalid, stale or excessive request from player {OwnerClientId}.");
    }

    private void MoveServer()
    {
        // NGO's clock advances in PreUpdate, after FixedUpdate. Use the server's
        // monotonic clock so an expired input cannot survive that extra frame.
        double now = Time.realtimeSinceStartupAsDouble;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        TestControlStepTime = now;
#endif
        bool fresh = now - lastInputTime <= CoopControl.InputTimeout;
        if (!fresh)
        {
            serverInputs.Clear(); serverInput = default; streamStarted = false; streamStartedAt = double.NegativeInfinity;
            processedInput = lastInput;
        }
        if (!streamStarted && serverInputs.Count > 0 && (serverInputs.Count >= 2 || now - streamStartedAt >= 0.04)) streamStarted = true;
        if (fresh && streamStarted && serverInputs.Count > 0)
        {
            serverInput = serverInputs.Dequeue();
            processedInput = serverInput.Sequence;
        }
        bool active = CanAct && serverInput.Active && fresh;
        Aiming.Value = active && (hasQueuedShot ? queuedShot.Aim : serverInput.Aim);
        var movement = serverInput;
        movement.Aim = Aiming.Value;
        MoveSpeed.Value = CoopMovement.Simulate(controller, ref motor, movement, Health.Value > 0, active, Skills.MovementScale);
        serverInput.Dodge = false; // One edge, even if the queue runs dry.
        Dodging.Value = motor.Dodging;
        if (motor.Dodging) Aiming.Value = Reloading.Value = false;
        UpdateSupport(active, NetworkManager.ServerTime.Time);
        if (RescueDeadline.Value > 0) Aiming.Value = false;
    }

    [Rpc(SendTo.Owner, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Server)]
    private void MovementSnapshotRpc(CoopMovementSnapshot snapshot)
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (TestSuspendSnapshots) return;
        if (TestNetworkDelay > 0)
        {
            if (testSnapshots.Count < 64) testSnapshots.Add((Time.realtimeSinceStartupAsDouble + TestNetworkDelay, snapshot));
            return;
        }
#endif
        AcceptSnapshot(snapshot);
    }

    private void AcceptSnapshot(CoopMovementSnapshot snapshot)
    {
        if (prediction == null) return;
        if (snapshot.Epoch != ControlEpoch.Value)
        {
            if (CoopControl.Newer(snapshot.Epoch, ControlEpoch.Value) &&
                (!futureSnapshot.HasValue || CoopControl.Newer(snapshot.Tick, futureSnapshot.Value.Tick))) futureSnapshot = snapshot;
            return;
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (TestLastSnapshot.Epoch != snapshot.Epoch || CoopControl.Newer(snapshot.Tick, TestLastSnapshot.Tick))
            TestLastSnapshot = snapshot;
#endif
        prediction.Reconcile(snapshot);
    }

    [Rpc(SendTo.Server, RequireOwnership = true)]
    private void FireRpc(CoopShotRequest request)
    {
        if (!shotBudget.Take(NetworkManager.ServerTime.Time))
        { RejectControl(); AcknowledgeRpc(request.Epoch, request.Sequence); return; }
        double now = NetworkManager.ServerTime.Time;
        double rtt = IsOwner ? 0 : NetworkManager.NetworkConfig.NetworkTransport.GetCurrentRtt(OwnerClientId) / 1000.0;
        bool valid = request.Epoch == ControlEpoch.Value && request.Valid && CoopControl.Newer(request.Sequence, lastRequest) &&
            CoopLagCompensation.ValidTime(request.ViewTime, now, rtt, lastShotViewTime);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (!valid) TestShotRejection = $"validation epoch={request.Epoch}/{ControlEpoch.Value}, seq={request.Sequence}/{lastRequest}, age={now - request.ViewTime:F3}, rtt={rtt:F3}";
#endif
        if (valid) lastRequest = request.Sequence;
        if (!valid || hasQueuedShot || !CanAct || HandsBusy || Reloading.Value || Ammo.Value <= 0 || NetworkManager.ServerTime.Time < nextServerShot)
        {
            AcknowledgeRpc(request.Epoch, request.Sequence);
            return;
        }
        queuedShot = request;
        queuedShot.ViewTime = Math.Min(request.ViewTime, now);
        lastShotViewTime = queuedShot.ViewTime;
        queuedAt = Time.realtimeSinceStartupAsDouble;
        hasQueuedShot = true;
    }

    private void ExecuteShot(CoopShotRequest request)
    {
        if (request.Epoch != ControlEpoch.Value || !CanAct || HandsBusy || Reloading.Value || Ammo.Value <= 0 || NetworkManager.ServerTime.Time < nextServerShot)
        { AcknowledgeRpc(request.Epoch, request.Sequence); return; }
        double now = NetworkManager.ServerTime.Time;
        var pose = new CoopShotOriginHistory.Pose { Time = now, Position = transform.position, Rotation = transform.rotation, Muzzle = vfx.MuzzlePosition };
        bool originValid = request.InputSequence == 0 ? lastInput == 0 : shotOrigins.Find(request.InputSequence, now, out pose);
        if (!originValid || pose.Time < request.ViewTime - CoopLagCompensation.FutureTolerance || now - request.ViewTime > CoopLagCompensation.MaxRewind)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            TestShotRejection = $"origin valid={originValid}, input={request.InputSequence}/{processedInput}, poseAge={now - pose.Time:F3}, viewAge={now - request.ViewTime:F3}";
#endif
            AcknowledgeRpc(request.Epoch, request.Sequence); return;
        }
        var stats = RifleStats;
        nextServerShot = NetworkManager.ServerTime.Time + 1 / Mathf.Max(0.01f, stats.FireRate);
        Ammo.Value--;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        TestLastShotOrigin = pose.Position; TestAcceptedShots++;
#endif
        // Reconstruct the view from server position. No client origin, hit or direction is trusted.
        Physics.SyncTransforms();
        shotQueryTime = IsOwner ? null : request.ViewTime;
        try
        {
            Ray view = CoopAim.ViewRay(pose.Position, request.Yaw, request.Pitch, request.Aim, shotQueryTime);
            Vector3 aimPoint = Trace(view.origin, view.direction, rifle.range, out _);
            Vector3 direction = (aimPoint - pose.Muzzle).normalized;
            float spread = request.Aim ? stats.ShoulderSpread : stats.HipSpread;
            Vector3 right = Vector3.Cross(Vector3.up, direction).normalized;
            if (right.sqrMagnitude < 0.01f) right = pose.Rotation * Vector3.right;
            direction = Quaternion.AngleAxis(UnityEngine.Random.Range(-spread, spread), right) *
                Quaternion.AngleAxis(UnityEngine.Random.Range(-spread, spread), Vector3.up) * direction.normalized;
            Vector3 origin = pose.Muzzle;
            Vector3 chest = pose.Position + Vector3.up * 1.2f;
            Vector3 toMuzzle = origin - chest;
            Vector3 end;
            CoopLagCompensation.Hit hit;
            // A barrel protruding through a wall must not shoot through that wall.
            Trace(chest, toMuzzle.normalized, toMuzzle.magnitude, out var obstruction);
            if (obstruction.Collider != null) end = DamageTrace(chest, toMuzzle.normalized, toMuzzle.magnitude, stats.Damage, out hit);
            else end = DamageTrace(origin, direction, rifle.range, stats.Damage, out hit);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (CoopSmokeDriver.Running) Debug.Log($"[CoopSmoke] Shot accepted: {request.Sequence}, muzzle={origin}, hit={(hit.Collider != null ? hit.Collider.name : "none")}, end={end}");
#endif
            ShotRpc(request.Epoch, request.Sequence, origin, end);
        }
        finally { shotQueryTime = null; }
        AcknowledgeRpc(request.Epoch, request.Sequence);
    }

    private Vector3 Trace(Vector3 origin, Vector3 direction, float range, out CoopLagCompensation.Hit result)
    {
        result = default;
        float nearest = range;
        foreach (var hit in CoopLagCompensation.Raycast(origin, direction, range, rifle.hitMask, shotQueryTime))
        {
            if (hit.Distance >= nearest || (hit.Enemy != null && hit.Enemy.IsDead)) continue;
            nearest = hit.Distance;
            result = hit;
        }
        return origin + direction * nearest;
    }

    private Vector3 DamageTrace(Vector3 origin, Vector3 direction, float range, float damage, out CoopLagCompensation.Hit lastHit)
    {
        lastHit = default;
        Vector3 end = origin + direction * range;
        var hits = CoopLagCompensation.Raycast(origin, direction, range, rifle.hitMask, shotQueryTime);
        var targets = new HashSet<EnemyHealth>();
        bool damaged = false;
        int limit = Skills != null ? Skills.RifleTargetLimit : 1;
        foreach (var hit in hits)
        {
            var enemy = hit.Enemy;
            if (enemy != null && (enemy.IsDead || !targets.Add(enemy))) continue;
            lastHit = hit;
            end = hit.Point;
            if (enemy == null) break;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (reportDebugHits && targets.Count == 1) ReportDebugHit(enemy);
#endif
            float before = enemy.currentHealth;
            enemy.TakeDamage(damage * (targets.Count > 1 ? 0.5f : 1), hit.Point, direction, this);
            damaged |= enemy.currentHealth < before;
            if (enemy.currentHealth < before && !enemy.IsDead) Skills?.ApplyHitEffects(enemy);
            if (targets.Count >= limit) break;
        }
        if (damaged) Skills?.OnAttackHit();
        return end;
    }

    [Rpc(SendTo.Owner)]
    private void AcknowledgeRpc(uint epoch, uint shot) { if (epoch == ControlEpoch.Value) pendingShots.Remove(shot); }

    [Rpc(SendTo.Everyone)]
    private void ShotRpc(uint epoch, uint shot, Vector3 origin, Vector3 end)
    {
        if (epoch != visualEpoch)
        {
            if (!CoopControl.Newer(epoch, visualEpoch)) return;
            visualEpoch = epoch; lastVisual = 0;
        }
        if (shot <= lastVisual) return;
        lastVisual = shot;
        if (!IsOwner) PlayMuzzle(end - origin);
        vfx.PlayTracerFromMuzzle(vfx.VisualOrigin(origin), end);
    }

    private void PlayMuzzle(Vector3 direction)
    {
        vfx.PlayMuzzleFlash(vfx.MuzzlePosition, direction);
        if (rifle.fireClip != null) gunAudio.PlayOneShot(rifle.fireClip, 0.65f);
    }

    [Rpc(SendTo.Server, RequireOwnership = true)]
    private void ReloadRpc(uint epoch)
    {
        if (epoch != ControlEpoch.Value || !CanAct || HandsBusy || Reloading.Value || Ammo.Value >= RifleStats.MagazineSize || Reserve.Value <= 0) return;
        Reloading.Value = true;
        reloadEnd = NetworkManager.ServerTime.Time + RifleStats.ReloadTime;
        ReloadSoundRpc();
    }

    [Rpc(SendTo.Everyone)]
    private void ReloadSoundRpc() { if (rifle.reloadClip != null) gunAudio.PlayOneShot(rifle.reloadClip, 0.6f); }

    public void TakeDamage(float amount, Vector3 point, Vector3 direction)
    {
        if (!IsServer || !CanAct || motor.AvoidsDamage || !float.IsFinite(amount) || amount <= 0 || NetworkManager.ServerTime.Time < invulnerableUntil) return;
        if (RescueDeadline.Value > 0)
        {
            RescueDeadline.Value = 0;
            waitForRescueRelease = true;
        }
        if (Skills != null) amount = Skills.AbsorbDamage(amount);
        if (amount <= 0) return;
        Health.Value = Mathf.Max(0, Health.Value - amount);
        HitRpc();
        if (Health.Value <= 0)
        {
            Skills?.ClearEffects();
            Reloading.Value = false;
            ResetControl();
            DownDeadline.Value = NetworkManager.ServerTime.Time + DownDuration;
            var stats = Stats.Value; stats.Downs++; Stats.Value = stats;
        }
    }

    public void Heal(float amount)
    {
        if (IsServer && Health.Value > 0 && float.IsFinite(amount) && amount > 0)
            Health.Value = Mathf.Min(MaxHealth.Value, Health.Value + amount);
    }
    public void IncreaseMaxHealth(float amount)
    {
        if (!IsServer || !float.IsFinite(amount) || amount <= 0) return;
        MaxHealth.Value += amount;
        Heal(amount);
    }
    public void CancelCombatForReward()
    {
        if (!IsServer) return;
        FinishDown();
        Reloading.Value = false;
        ResetControl();
    }

    [Rpc(SendTo.Owner)]
    private void HitRpc() { LastHitTime = Time.unscaledTime; }

    public void BeginWave(Vector3 position, float invulnerability, bool relocate = false)
    {
        if (!IsServer) return;
        bool revive = Health.Value <= 0;
        FinishDown();
        if (revive) Health.Value = MaxHealth.Value;
        if (revive || relocate)
        {
            controller.enabled = false;
            if (relocate) transform.rotation = Quaternion.identity;
            transform.position = position;
            GetComponent<CoopOwnerTransform>().Teleport(position, transform.rotation, transform.localScale);
            controller.enabled = true;
            motor.FallSpeed = 0;
        }
        Ammo.Value = RifleStats.MagazineSize;
        Reserve.Value = stageReserveAmmo + (Skills != null ? Skills.ConsumeAmmoBonus() : 0);
        Reloading.Value = false;
        invulnerableUntil = NetworkManager.ServerTime.Time + invulnerability;
        ResetControl();
    }

    private void OnControlEpoch(uint previous, uint current)
    {
        if (!IsOwner) return;
        dodgeRequested = false;
        pendingShots.Clear();
        inputSequence = sequence = 0;
        nextInputTime = nextLocalShot = 0;
        outgoingInputs.Clear();
        prediction?.Reset(current);
        if (futureSnapshot.HasValue && futureSnapshot.Value.Epoch == current) AcceptSnapshot(futureSnapshot.Value);
        futureSnapshot = null;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        debugHitUntil = 0;
        testInputPackets.Clear(); testSnapshots.Clear();
#endif
        input.SuppressCombatInput();
    }

    private void ResetControl()
    {
        Dodging.Value = false;
        RescueDeadline.Value = 0;
        waitForRescueRelease = false;
        Ping.Value = default;
        ControlEpoch.Value++;
        serverInput = default;
        serverInputs.Clear(); streamStarted = false; streamStartedAt = double.NegativeInfinity;
        lastInput = lastRequest = processedInput = 0;
        lastInputTime = double.NegativeInfinity;
        hasQueuedShot = false;
        shotOrigins.Clear(); lastShotViewTime = double.NegativeInfinity;
        motor = CoopMovement.At(transform);
        nextSnapshotTime = 0;
        Aiming.Value = false;
        MoveSpeed.Value = 0;
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    // Tests use the same RPC path as real input, never local CharacterController.Move.
    public void TestMove(Vector3 worldDirection, bool sprint = false, bool aim = false)
    {
        TestInput = new CoopInputState { Active = true, Move = new Vector2(worldDirection.x, worldDirection.z),
            Yaw = 0, Pitch = 0, Sprint = sprint, Aim = aim };
    }

    public void TestFireAt(Vector3 point) => FireRpc(TestPrepareShot(point));

    public CoopShotRequest TestPrepareShot(Vector3 point)
    {
        Vector3 origin = PredictedPosition;
        Vector3 direction = point - (origin + Vector3.up * 1.8f);
        float yaw = 0, pitch = 0;
        for (int i = 0; i < 8; i++)
        {
            yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            pitch = Mathf.Clamp(-Mathf.Atan2(direction.y, new Vector2(direction.x, direction.z).magnitude) * Mathf.Rad2Deg, -35, 70);
            direction = point - CoopAim.ViewRay(origin, yaw, pitch, true).origin;
        }
        return new CoopShotRequest { Epoch = ControlEpoch.Value, Sequence = ++sequence, Yaw = yaw, Pitch = pitch, Aim = true,
            InputSequence = inputSequence, ViewTime = CoopLagCompensation.ViewTime(NetworkManager) };
    }

    public void TestReload() => ReloadRpc(ControlEpoch.Value);
    public void TestSubmit(CoopInputState command)
    {
        var batch = new CoopInputBatch { Count = 1 }; batch[0] = command;
        InputRpc(batch);
    }
    public void TestPredictionOffset(Vector3 offset) => prediction?.TestOffset(offset);
    public void TestSnapshot(CoopMovementSnapshot snapshot) => AcceptSnapshot(snapshot);
    public void TestSubmitShot(CoopShotRequest command)
    {
        if (IsOwner && command.Epoch == ControlEpoch.Value) pendingShots.Add(command.Sequence);
        FireRpc(command);
    }
#endif

    private void OnDodgeChanged(bool previous, bool current)
    {
        if (!current) { roll?.Cancel(); return; }
        if (animator == null) return;
        if (roll == null)
        {
            roll = animator.GetComponent<DodgeRollAnimation>();
            if (roll == null) roll = animator.gameObject.AddComponent<DodgeRollAnimation>();
            roll.Initialize(animator);
        }
        roll.Play(CoopMovement.RollTicks * CoopMovement.Step);
    }

    private void Animate()
    {
        if (animator == null) return;
        bool dead = Health.Value <= 0;
        SetBool("IsDead", dead);
        float speed = prediction != null ? prediction.MoveSpeed : MoveSpeed.Value;
        SetBool("IsAim", IsOwner ? DisplayAiming : Aiming.Value);
        SetBool("IsSprint", speed > 0.85f);
        SetBool("IsGrounded", true);
        SetBool("IsReloading", Reloading.Value);
        SetFloat("MoveSpeed", dead ? 0 : speed);
        if (dead != deadAnimation)
        {
            if (dead && animatorParameters.Contains(Animator.StringToHash("Die"))) animator.SetTrigger("Die");
            else if (!dead) { animator.Rebind(); animator.Update(0); }
            deadAnimation = dead;
        }
    }

    private void SetBool(string name, bool value) { int id = Animator.StringToHash(name); if (animatorParameters.Contains(id)) animator.SetBool(id, value); }
    private void SetFloat(string name, float value) { int id = Animator.StringToHash(name); if (animatorParameters.Contains(id)) animator.SetFloat(id, value); }

    public override void OnNetworkDespawn()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        reportDebugHits = positionDebug = false;
        debugHitUntil = 0;
        TestLastSnapshot = default;
#endif
        ControlEpoch.OnValueChanged -= OnControlEpoch;
        Dodging.OnValueChanged -= OnDodgeChanged;
        if (roll != null) roll.Cancel();
        prediction?.Dispose(); prediction = null;
        if (CoopMatchController.Instance != null) CoopMatchController.Instance.Unregister(this);
        input.enabled = false;
        if (View != null) Destroy(View.gameObject);
        if (Local == this) Local = null;
    }
}
