using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace FocusApp.Core.Content;

/// <summary>
/// The small part of DNS we answer ourselves: a name error, or a CNAME to a strict search host.
/// Everything else is forwarded unchanged.
/// </summary>
public static class DnsWire
{
    public static byte[] BuildQuery(ushort id, string name, ushort type = 1)
    {
        var bytes = new List<byte>(64)
        {
            (byte)(id >> 8), (byte)id, 0x01, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        };
        WriteName(bytes, name);
        bytes.Add((byte)(type >> 8));
        bytes.Add((byte)type);
        bytes.Add(0);
        bytes.Add(1);
        return bytes.ToArray();
    }

    public static bool TryReadQuestion(ReadOnlySpan<byte> packet, out string name, out int questionEnd)
    {
        name = "";
        questionEnd = 0;
        if (packet.Length < 12)
        {
            return false;
        }

        if (BinaryPrimitives.ReadUInt16BigEndian(packet[4..]) != 1)
        {
            return false;
        }

        if (!TryReadName(packet, 12, out name, out var next))
        {
            return false;
        }

        if (next + 4 > packet.Length || string.IsNullOrEmpty(name))
        {
            return false;
        }

        questionEnd = next + 4;
        return true;
    }

    public static byte[] NameError(ReadOnlySpan<byte> query)
    {
        if (!TryReadQuestion(query, out _, out var end))
        {
            return [];
        }

        var response = query[..end].ToArray();
        WriteHeader(response, rcode: 3, answers: 0);
        return response;
    }

    /// <summary>
    /// A CNAME plus the target's addresses. Windows does not look up the alias itself,
    /// so a reply with only the CNAME leaves the name unresolved.
    /// Returns an empty packet when this query type has no address to attach.
    /// </summary>
    public static byte[] Alias(ReadOnlySpan<byte> query, string target, IReadOnlyList<IPAddress> addresses)
    {
        if (!TryReadQuestion(query, out _, out var end))
        {
            return [];
        }

        var questionType = BinaryPrimitives.ReadUInt16BigEndian(query.Slice(end - 4, 2));
        var selected = SelectAddresses(questionType, addresses);
        if (selected.Count == 0)
        {
            return [];
        }

        var answer = new List<byte>(end + 96);
        for (var i = 0; i < end; i++)
        {
            answer.Add(query[i]);
        }

        answer.Add(0xC0);
        answer.Add(0x0C);
        answer.Add(0);
        answer.Add(5);
        answer.Add(0);
        answer.Add(1);
        answer.Add(0);
        answer.Add(0);
        answer.Add(1);
        answer.Add(44);
        var nameAt = answer.Count;
        answer.Add(0);
        answer.Add(0);
        var targetAt = answer.Count;
        WriteName(answer, target);
        var length = answer.Count - nameAt - 2;
        answer[nameAt] = (byte)(length >> 8);
        answer[nameAt + 1] = (byte)length;

        foreach (var address in selected)
        {
            answer.Add((byte)(0xC0 | (targetAt >> 8)));
            answer.Add((byte)targetAt);
            var kind = address.AddressFamily == AddressFamily.InterNetwork ? (ushort)1 : (ushort)28;
            var raw = address.GetAddressBytes();
            answer.Add((byte)(kind >> 8));
            answer.Add((byte)kind);
            answer.Add(0);
            answer.Add(1);
            answer.Add(0);
            answer.Add(0);
            answer.Add(1);
            answer.Add(44);
            answer.Add((byte)(raw.Length >> 8));
            answer.Add((byte)raw.Length);
            answer.AddRange(raw);
        }

        var response = answer.ToArray();
        WriteHeader(response, rcode: 0, answers: 1 + selected.Count);
        return response;
    }

    public static IReadOnlyList<IPAddress> ReadAddresses(ReadOnlySpan<byte> packet)
    {
        var addresses = new List<IPAddress>();
        if (!TryReadQuestion(packet, out _, out var offset))
        {
            return addresses;
        }

        var count = packet.Length < 8 ? 0 : (packet[6] << 8) | packet[7];
        for (var i = 0; i < count && offset < packet.Length; i++)
        {
            if (!TryReadName(packet, offset, out _, out var next) || next + 10 > packet.Length)
            {
                break;
            }

            var type = BinaryPrimitives.ReadUInt16BigEndian(packet.Slice(next, 2));
            var rdLength = BinaryPrimitives.ReadUInt16BigEndian(packet.Slice(next + 8, 2));
            var data = next + 10;
            if (data + rdLength > packet.Length)
            {
                break;
            }

            if (type == 1 && rdLength == 4)
            {
                addresses.Add(new IPAddress(packet.Slice(data, 4)));
            }
            else if (type == 28 && rdLength == 16)
            {
                addresses.Add(new IPAddress(packet.Slice(data, 16)));
            }

            offset = data + rdLength;
        }

        return addresses;
    }

    public static int ResponseCode(ReadOnlySpan<byte> packet) =>
        packet.Length < 4 ? -1 : packet[3] & 0x0F;

    public static string? FirstAliasTarget(ReadOnlySpan<byte> packet)
    {
        if (!TryReadQuestion(packet, out _, out var end) || end + 12 >= packet.Length)
        {
            return null;
        }

        if (!TryReadName(packet, end + 12, out var target, out _))
        {
            return null;
        }

        return target;
    }

    private static void WriteHeader(byte[] response, int rcode, int answers)
    {
        var rd = response[2] & 0x01;
        response[2] = (byte)(0x80 | rd);
        response[3] = (byte)(0x80 | rcode);
        response[6] = (byte)(answers >> 8);
        response[7] = (byte)answers;
        response[8] = 0;
        response[9] = 0;
        response[10] = 0;
        response[11] = 0;
    }

    private static List<IPAddress> SelectAddresses(ushort questionType, IReadOnlyList<IPAddress> addresses)
    {
        var selected = new List<IPAddress>();
        var wantV4 = questionType is 1 or 255;
        var wantV6 = questionType is 28 or 255;
        var haveRequested = false;
        foreach (var address in addresses)
        {
            if (address.IsIPv4MappedToIPv6)
            {
                continue;
            }

            if (address.AddressFamily == AddressFamily.InterNetwork)
            {
                if (wantV4)
                {
                    haveRequested = true;
                }

                if (wantV4 || wantV6)
                {
                    selected.Add(address);
                }
            }
            else if (address.AddressFamily == AddressFamily.InterNetworkV6)
            {
                if (wantV6)
                {
                    haveRequested = true;
                }

                if (wantV4 || wantV6)
                {
                    selected.Add(address);
                }
            }
        }

        return haveRequested ? selected : [];
    }

    private static void WriteName(List<byte> bytes, string name)
    {
        foreach (var label in name.Trim('.').Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            var text = Encoding.ASCII.GetBytes(label);
            bytes.Add((byte)text.Length);
            bytes.AddRange(text);
        }

        bytes.Add(0);
    }

    private static bool TryReadName(ReadOnlySpan<byte> packet, int offset, out string name, out int next)
    {
        name = "";
        next = offset;
        var labels = new List<string>();
        var hops = 0;
        var moved = false;
        var cursor = offset;
        while (cursor < packet.Length && hops < 16)
        {
            var length = packet[cursor];
            if (length == 0)
            {
                if (!moved)
                {
                    next = cursor + 1;
                }

                name = string.Join('.', labels);
                return labels.Count > 0;
            }

            if ((length & 0xC0) == 0xC0)
            {
                if (cursor + 1 >= packet.Length)
                {
                    return false;
                }

                var pointer = ((length & 0x3F) << 8) | packet[cursor + 1];
                if (!moved)
                {
                    next = cursor + 2;
                    moved = true;
                }

                cursor = pointer;
                hops++;
                continue;
            }

            if (cursor + 1 + length > packet.Length)
            {
                return false;
            }

            labels.Add(Encoding.ASCII.GetString(packet.Slice(cursor + 1, length)));
            cursor += 1 + length;
            if (!moved)
            {
                next = cursor;
            }
        }

        return false;
    }
}
