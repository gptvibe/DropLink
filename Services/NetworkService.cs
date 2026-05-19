using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace DropLink.Services;

public interface INetworkService
{
    IPAddress? GetLanIpAddress();

    IReadOnlyList<IPAddress> GetLanIpAddresses();
}

public sealed class NetworkService : INetworkService
{
    public IPAddress? GetLanIpAddress()
    {
        var addresses = GetLanIpAddresses();
        return addresses.Count > 0 ? addresses[0] : null;
    }

    public IReadOnlyList<IPAddress> GetLanIpAddresses()
    {
        return NetworkInterface.GetAllNetworkInterfaces()
            .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up)
            .Where(adapter => adapter.NetworkInterfaceType is NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.Ethernet)
            .SelectMany(GetScoredAddresses)
            .OrderByDescending(candidate => candidate.Score)
            .Select(candidate => candidate.Address)
            .Distinct()
            .ToArray();
    }

    private static IEnumerable<ScoredAddress> GetScoredAddresses(NetworkInterface adapter)
    {
        var properties = adapter.GetIPProperties();
        var hasGateway = properties.GatewayAddresses.Any(gateway =>
            gateway.Address.AddressFamily == AddressFamily.InterNetwork &&
            !IPAddress.Any.Equals(gateway.Address));

        foreach (var address in properties.UnicastAddresses)
        {
            if (address.Address.AddressFamily != AddressFamily.InterNetwork)
            {
                continue;
            }

            if (IPAddress.IsLoopback(address.Address) || IsApipa(address.Address))
            {
                continue;
            }

            var score = 0;
            if (IsPrivateIpv4(address.Address))
            {
                score += 20;
            }

            if (hasGateway)
            {
                score += 10;
            }

            if (adapter.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
            {
                score += 5;
            }

            yield return new ScoredAddress(address.Address, score);
        }
    }

    private static bool IsPrivateIpv4(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return bytes[0] == 10 ||
            (bytes[0] == 172 && bytes[1] is >= 16 and <= 31) ||
            (bytes[0] == 192 && bytes[1] == 168);
    }

    private static bool IsApipa(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return bytes[0] == 169 && bytes[1] == 254;
    }

    private sealed record ScoredAddress(IPAddress Address, int Score);
}
