using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace FocusApp.Core.Update;

/// <summary>Reads the first IPv4 address from a Cloudflare DNS-over-HTTPS JSON reply.</summary>
public static class DohAnswer
{
    public static IPAddress? FirstIPv4(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("Answer", out var answers))
            {
                return null;
            }

            foreach (var item in answers.EnumerateArray())
            {
                if (!item.TryGetProperty("type", out var type) || type.GetInt32() != 1)
                {
                    continue;
                }

                if (item.TryGetProperty("data", out var data)
                    && IPAddress.TryParse(data.GetString(), out var address)
                    && address.AddressFamily == AddressFamily.InterNetwork)
                {
                    return address;
                }
            }
        }
        catch (JsonException)
        {
            return null;
        }

        return null;
    }
}
