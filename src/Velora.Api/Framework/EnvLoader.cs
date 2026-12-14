namespace Velora.Api.Framework;

public static class EnvLoader
{
    public static void Load(string path, bool overwrite = false)
    {
        if (!File.Exists(path)) return;

        foreach (var rawLine in File.ReadAllLines(path))
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith('#')) continue;

            var idx = line.IndexOf('=');
            if (idx <= 0) continue;

            var key = line[..idx].Trim();
            var val = line[(idx + 1)..].Trim().Trim('"', '\'');

            if (overwrite || string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
            {
                Environment.SetEnvironmentVariable(key, val);
            }
        }
    }

    public static string Env(string key, string fallback = "")
    {
        var v = Environment.GetEnvironmentVariable(key);
        return string.IsNullOrEmpty(v) ? fallback : v;
    }

    public static bool EnvBool(string key, bool fallback = false)
    {
        var v = Environment.GetEnvironmentVariable(key);
        return bool.TryParse(v, out var parsed) ? parsed : fallback;
    }
}
