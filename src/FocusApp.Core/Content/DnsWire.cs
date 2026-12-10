using System.Buffers.Binary;
using System.Text;

namespace FocusApp.Core.Content;

/// <summary>
/// The small part of DNS we answer ourselves: a name error, or a CNAME to a strict search host.
/// Everything else is forwarded unchanged.
/// </summary>
public static class DnsWire
{
    public static byte[] BuildQuery(ushort id, string name)
    {
        var bytes = new List<byte>(64)
        {
            (byte)(id >> 8), (byte)id, 0x01, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        };
        WriteName(bytes, name);
        bytes.Add(0);
        bytes.Add(1);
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

    public static byte[] Alias(ReadOnlySpan<byte> query, string target)
    {
        if (!TryReadQuestion(query, out _, out var end))
        {
            return [];
        }

        var answer = new List<byte>(end + 64);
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
        WriteName(answer, target);
        var length = answer.Count - nameAt - 2;
        answer[nameAt] = (byte)(length >> 8);
        answer[nameAt + 1] = (byte)length;
        var response = answer.ToArray();
        WriteHeader(response, rcode: 0, answers: 1);
        return response;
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
        response[6] = 0;
        response[7] = (byte)answers;
        response[8] = 0;
        response[9] = 0;
        response[10] = 0;
        response[11] = 0;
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
