using UnityEngine;

// Existing scenes reference this component. Authentication is handled by LoginScreenUI.
public class GameAuthDebugUI : MonoBehaviour
{
    private void OnGUI()
    {
        if (!Debug.isDebugBuild || FindAnyObjectByType<LoginScreenUI>() != null) return;
        bool online = GameSession.Instance != null && GameSession.Instance.AuthClient.IsSignedIn;
        GUI.Label(new Rect(24, 24, 240, 30), online ? "Steam online" : "Offline");
    }
}
