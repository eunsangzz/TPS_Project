using System;
using System.Net;
using System.Net.Sockets;
using UnityEngine;

// Shared by startup and UI so a server never initializes the login services.
public static class CoopLaunch
{
    public static bool IsServer => Debug.isDebugBuild && Array.IndexOf(Environment.GetCommandLineArgs(), "-coopServer") >= 0;
    public static bool ShowDirectMode => Debug.isDebugBuild &&
        Array.IndexOf(Environment.GetCommandLineArgs(), "-coopDirectDev") >= 0;

    public static bool ValidAddress(string value) =>
        !string.IsNullOrWhiteSpace(value) && value.Split('.').Length == 4 &&
        IPAddress.TryParse(value, out var address) && address.AddressFamily == AddressFamily.InterNetwork &&
        value == address.ToString() && value != "0.0.0.0" && value != "255.255.255.255" && address.GetAddressBytes()[0] < 224;

    public static bool ValidPort(string value, out ushort port) => ushort.TryParse(value, out port) && port > 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Start()
    {
        if (!Debug.isDebugBuild) return;
        string[] args = Environment.GetCommandLineArgs();
        int connect = Array.IndexOf(args, "-coopConnect");
        if (!IsServer && connect < 0) return;
        int portIndex = Array.IndexOf(args, "-coopPort");
        ushort port = 7777;
        if ((IsServer && connect >= 0) ||
            (portIndex >= 0 && (portIndex + 1 >= args.Length || !ValidPort(args[portIndex + 1], out port))) ||
            (connect >= 0 && (connect + 1 >= args.Length || !ValidAddress(args[connect + 1]))))
        {
            Debug.LogError("[Coop] Invalid server/connect arguments. Use an IPv4 address and port 1-65535; select one role.");
            Application.Quit(1);
            return;
        }
        CoopSessionController.Open();
        if (IsServer) CoopSessionController.Instance.StartDedicated(port);
        else CoopSessionController.Instance.JoinDirect(args[connect + 1], port.ToString());
    }
}
