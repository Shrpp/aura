using System.Net.Sockets;

namespace Aura;

/// <summary>Whether this PC can reach the internet.</summary>
internal static class InternetCheck
{
    private const int ConnectMs = 2500;

    /// <summary>
    /// Windows answers from what it already knows, without using the network. It can be wrong with
    /// some VPN and firewalls, so a "no" is confirmed by reaching Spotify, without sending anything.
    /// </summary>
    internal static async Task<bool> IsOnlineAsync() =>
        AskWindows() || await CanConnectAsync("api.spotify.com", 443);

    private static bool AskWindows()
    {
        try
        {
            return ((INetworkListManager)new NetworkListManager()).IsConnectedToInternet;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            // The service of Windows that knows it can be turned off.
            return false;
        }
    }

    internal static async Task<bool> CanConnectAsync(string host, int port)
    {
        using var client = new TcpClient();
        using var limit = new CancellationTokenSource(ConnectMs);
        try
        {
            await client.ConnectAsync(host, port, limit.Token);
            return true;
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException)
        {
            return false;
        }
    }

    [ComImport, Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B")]
    private class NetworkListManager;

    /// <summary>The first four are here only to keep the order that Windows expects.</summary>
    [
        ComImport,
        Guid("DCB00000-570F-4A9B-8D69-199FDBA5723B"),
        InterfaceType(ComInterfaceType.InterfaceIsDual)
    ]
    private interface INetworkListManager
    {
        void GetNetworks();
        void GetNetwork();
        void GetNetworkConnections();
        void GetNetworkConnection();
        bool IsConnectedToInternet { get; }
    }
}
