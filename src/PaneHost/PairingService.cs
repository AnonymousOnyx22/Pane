using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Pane.Protocol;

namespace PaneHost;

/// <summary>
/// Lets a PC pair with no typing and no clicks. A client connects to <see cref="Net.PairPort"/> and is
/// handed the pairing key, which it stores. This is deliberate: Pane is a tool for the owner's own PCs on
/// their own network. The only gate is that the request must come from this PC's local subnet, so anyone
/// on that same network can pair.
/// </summary>
public sealed class PairingService
{
    private readonly HostConfig _cfg;

    public PairingService(HostConfig cfg) => _cfg = cfg;

    public async Task RunAsync(CancellationToken ct)
    {
        TcpListener l;
        try { l = new TcpListener(IPAddress.Any, Net.PairPort); l.Start(); }
        catch (Exception ex) { Log.Info($"Pairing listener could not start: {ex.Message}"); return; }
        Log.Info($"Listening for pairing requests on TCP {Net.PairPort}.");
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var c = await l.AcceptTcpClientAsync(ct);
                _ = Task.Run(() => HandleAsync(c, ct), ct);
            }
        }
        catch (OperationCanceledException) { }
        finally { l.Stop(); }
    }

    private async Task HandleAsync(TcpClient c, CancellationToken ct)
    {
        using var _ = c;
        var ip = (c.Client.RemoteEndPoint as IPEndPoint)?.Address;
        try
        {
            if (ip == null || !IsOnLocalSubnet(ip))
            {
                Log.Info($"Pairing refused for {ip}: not on this local network.");
                return;
            }
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(10));
            using var ch = await SecureChannel.ServerHandshakeAsync(c.GetStream(), PairingKey.OpenPairingSecret, cts.Token);
            var req = await ch.ReceiveAsync(cts.Token);
            if (req == null || Messages.TypeOf(req) != MsgType.PairRequest) return;

            var name = new string(Messages.ReadText(req).Where(x => !char.IsControl(x)).Take(40).ToArray());
            Log.Info($"Paired with '{name}' ({ip}).");
            await ch.SendAsync(Messages.PairAccept(_cfg.PairingKey), cts.Token);
        }
        catch (Exception ex) { Log.Info($"Pairing with {ip} ended: {ex.Message}"); }
    }

    private static bool IsOnLocalSubnet(IPAddress remote)
    {
        if (remote.IsIPv4MappedToIPv6) remote = remote.MapToIPv4();
        if (IPAddress.IsLoopback(remote)) return true;
        if (remote.AddressFamily != AddressFamily.InterNetwork) return false;
        var r = remote.GetAddressBytes();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up) continue;
            foreach (var a in nic.GetIPProperties().UnicastAddresses)
            {
                if (a.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                byte[] local = a.Address.GetAddressBytes(), mask = a.IPv4Mask.GetAddressBytes();
                if (mask.All(b => b == 0)) continue;
                if (Enumerable.Range(0, 4).All(i => (local[i] & mask[i]) == (r[i] & mask[i]))) return true;
            }
        }
        return false;
    }
}
