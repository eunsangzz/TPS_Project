#if (UNITY_STANDALONE_WIN || UNITY_STANDALONE_OSX) && !UNITY_SERVER
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(SteamClient))]
public sealed class SteamClientInspector : Editor
{
    public override bool RequiresConstantRepaint() => Application.isPlaying;

    public override void OnInspectorGUI()
    {
        var client = (SteamClient)target;
        EditorGUILayout.LabelField("App ID", (GameAuthClient.Configured ? GameAuthClient.OnlineAppId : SteamClient.TestAppId).ToString());
        EditorGUILayout.LabelField("Steam API", client.Initialized ? "Ready" : "Unavailable");
        EditorGUILayout.LabelField("Steam account", client.LoggedOn ? "Connected" : "Offline");
        if (!client.LoggedOn) return;
        EditorGUILayout.LabelField("Steam ID", client.SteamId.ToString());
        EditorGUILayout.LabelField("Nickname", client.DisplayName);
        if (client.Avatar != null) GUILayout.Label(client.Avatar);
    }
}
#endif
