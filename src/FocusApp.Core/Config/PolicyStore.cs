using System.Text.Json;
using FocusApp.Core.Policy;

namespace FocusApp.Core.Config;

public sealed class PolicyStore
{
    private readonly string _path;

    public PolicyStore(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("A policy path is required.", nameof(path));
        }

        _path = path;
    }

    public string Path => _path;

    public PolicyDocument Load()
    {
        if (!File.Exists(_path))
        {
            return new PolicyDocument();
        }

        try
        {
            var json = File.ReadAllText(_path);
            var document = JsonSerializer.Deserialize<PolicyDocument>(json, PolicyJson.Options);
            return PolicyDocument.Normalize(document);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            try
            {
                File.Copy(_path, _path + ".bad", overwrite: true);
            }
            catch (IOException)
            {
                // Keep going with defaults. The unreadable file is still in place until the next successful save.
            }

            return new PolicyDocument();
        }
    }

    public void Save(PolicyDocument document)
    {
        var normalized = PolicyDocument.Normalize(document);
        var directory = System.IO.Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(normalized, PolicyJson.Options);
        var temporary = _path + ".tmp";
        File.WriteAllText(temporary, json);
        File.Move(temporary, _path, overwrite: true);
    }
}
