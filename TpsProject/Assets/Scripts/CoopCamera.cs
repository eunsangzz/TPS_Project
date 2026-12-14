using UnityEngine;
using UnityEngine.InputSystem;

public class CoopCamera : MonoBehaviour
{
    public Camera Camera { get; private set; }
    public float Yaw { get; private set; }
    public float Pitch => pitch;
    private float pitch = 10;
    private CoopPlayer owner;
    private ThirdPersonInput input;
    private CoopMatchPhase previousPhase = (CoopMatchPhase)255;
    public bool MenuOpen { get; private set; }

    public void Initialize(CoopPlayer player, ThirdPersonInput source)
    {
        owner = player;
        input = source;
        Yaw = player.transform.eulerAngles.y;
        Camera = gameObject.AddComponent<Camera>();
        Camera.nearClipPlane = 0.1f;
        Camera.farClipPlane = 2500;
        Camera.fieldOfView = 65;
        gameObject.tag = "MainCamera";
        gameObject.AddComponent<AudioListener>();
    }

    private void LateUpdate()
    {
        if (owner == null) return;
        var phase = CoopMatchController.Instance != null ? CoopMatchController.Instance.Phase.Value : CoopMatchPhase.GameOver;
        bool gameOver = phase == CoopMatchPhase.GameOver;
        if (phase != previousPhase)
        {
            previousPhase = phase;
            if (phase == CoopMatchPhase.BossArrival) { Yaw = 0; pitch = 7; }
            MenuOpen = false;
            Cursor.lockState = phase == CoopMatchPhase.Fighting ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = Cursor.lockState != CursorLockMode.Locked;
            input.SuppressCombatInput();
        }
        if (gameOver) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        else if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            MenuOpen = !MenuOpen;
            Cursor.lockState = !MenuOpen && phase == CoopMatchPhase.Fighting ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = Cursor.lockState != CursorLockMode.Locked;
        }
        CoopPlayer target = owner;
        if (owner.Health.Value <= 0 && !owner.Downed && CoopMatchController.Instance != null)
            foreach (var player in CoopMatchController.Instance.Players)
                if (player != owner && player.Health.Value > 0) { target = player; break; }
        if (phase == CoopMatchPhase.Fighting && Cursor.lockState == CursorLockMode.Locked)
        {
            Yaw = Mathf.DeltaAngle(0, Yaw + input.Look.x * 0.05f * GameSettings.MouseSensitivity);
            pitch = Mathf.Clamp(pitch - input.Look.y * 0.05f * GameSettings.MouseSensitivity, -35, 70);
        }
        Ray view = CoopAim.ViewRay(target.PresentationPosition, Yaw, pitch, owner.DisplayAiming);
        transform.SetPositionAndRotation(view.origin, Quaternion.Euler(pitch, Yaw, 0));
        Camera.fieldOfView = Mathf.Lerp(Camera.fieldOfView, owner.DisplayAiming ? 50 : 65, Time.deltaTime * 12);
    }
}
