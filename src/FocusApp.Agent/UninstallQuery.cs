using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using FocusApp.Core.Ipc;
using FocusApp.Core.Policy;

namespace FocusApp.Agent;

internal static class UninstallQuery
{
    public static bool IsAllowed()
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", FocusPipe.Name, PipeDirection.InOut, PipeOptions.None);
            pipe.Connect(3000);
            var json = JsonSerializer.Serialize(new FocusMessage { Type = "uninstallCheck" }, PolicyJson.Options);
            var body = Encoding.UTF8.GetBytes(json);
            var frame = new byte[4 + body.Length];
            BinaryPrimitives.WriteInt32LittleEndian(frame, body.Length);
            body.CopyTo(frame, 4);
            pipe.Write(frame);
            pipe.Flush();
            var answer = Read(pipe);
            return answer?.UninstallAllowed == true;
        }
        catch
        {
            return false;
        }
    }

    private static FocusMessage? Read(Stream stream)
    {
        var header = new byte[4];
        if (!ReadExact(stream, header))
        {
            return null;
        }

        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length <= 0 || length > 1024 * 256)
        {
            return null;
        }

        var body = new byte[length];
        if (!ReadExact(stream, body))
        {
            return null;
        }

        return JsonSerializer.Deserialize<FocusMessage>(Encoding.UTF8.GetString(body), PolicyJson.Options);
    }

    private static bool ReadExact(Stream stream, byte[] buffer)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = stream.Read(buffer, offset, buffer.Length - offset);
            if (read == 0)
            {
                return false;
            }

            offset += read;
        }

        return true;
    }
}
