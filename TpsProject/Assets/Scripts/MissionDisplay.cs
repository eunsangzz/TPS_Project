using UnityEngine;
using TMPro;

public class MissionDisplay : MonoBehaviour
{
    private SoloMission solo;
    private CoopMatchController match;
    private Canvas canvas;
    private RectTransform area;
    private TextMeshProUGUI caption, marker;
    private Camera view;
    private LineRenderer ring;
    private Material material;

    private void Start()
    {
        solo = GetComponent<SoloMission>();
        match = GetComponent<CoopMatchController>();
        canvas = CombatHUDStyle.CreateCanvas("Objective", out area);
        caption = CombatHUDStyle.Text("ObjectiveStatus", area, Vector2.zero, new Vector2(1280, 40), 24);
        caption.rectTransform.anchorMin = caption.rectTransform.anchorMax = new Vector2(0.5f, 1);
        caption.rectTransform.anchoredPosition = new Vector2(0, -155);
        marker = CombatHUDStyle.Text("Beacon", area, Vector2.zero, new Vector2(200, 38), 24);
        marker.color = caption.color = new Color(1, 0.84f, 0.23f);
        ring = new GameObject("MissionZone").AddComponent<LineRenderer>();
        ring.transform.SetParent(transform, false);
        ring.positionCount = 48;
        ring.loop = true;
        ring.widthMultiplier = 0.15f;
        material = new Material(Shader.Find("Sprites/Default"));
        ring.sharedMaterial = material;
        ring.startColor = ring.endColor = marker.color;
    }

    private void LateUpdate()
    {
        bool active = solo != null ? solo.enabled && Time.timeScale > 0 : match != null && match.IsSpawned && match.Fighting;
        canvas.enabled = ring.enabled = active;
        if (!active) return;
        if (view == null) view = Camera.main ?? FindAnyObjectByType<Camera>();
        if (view == null) return;
        var zone = solo != null ? solo.Zone : match.Objective.Value;
        int wave = solo != null ? GetComponent<StageManager>().CurrentStage : match.Wave.Value;
        int percent = solo != null ? solo.Progress : match.ObjectiveProgress.Value;
        int remaining = solo != null ? GetComponent<StageManager>().Living.Count : match.Enemies.Value;
        double seconds = solo != null ? solo.Deadline - Time.time : match.MissionDeadline.Value - match.NetworkManager.ServerTime.Time;
        string task = wave == 1 ? "DEFEND & CLEAR" : remaining > 0 ? "ELIMINATE HOSTILES" :
            wave == 2 ? "STAND IN ZONE TO ACTIVATE" : "GROUP UP FOR EXTRACTION";
        caption.text = $"{task}    {percent}%    {Mathf.Max(0, Mathf.CeilToInt((float)seconds))}s";
        var point = view.WorldToViewportPoint(zone + Vector3.up * 2);
        if (point.z < 0) { point.x = 1 - point.x; point.y = 0; }
        marker.rectTransform.anchorMin = marker.rectTransform.anchorMax =
            new Vector2(Mathf.Clamp(point.x, 0.09f, 0.91f), Mathf.Clamp(point.y, 0.19f, 0.78f));
        marker.text = $"[ {Vector3.Distance(view.transform.position, zone):0} m ]";
        if (ring.transform.position == zone) return;
        ring.transform.position = zone;
        for (int i = 0; i < ring.positionCount; i++)
            ring.SetPosition(i, zone + Vector3.up * 0.2f + Quaternion.Euler(0, i * 360f / ring.positionCount, 0) * Vector3.forward * MissionRules.Radius);
    }

    private void OnDestroy()
    {
        CombatHUDStyle.DestroyCanvas(canvas);
        if (material != null) Destroy(material);
    }
}
