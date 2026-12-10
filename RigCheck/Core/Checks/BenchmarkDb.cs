using System.Text.Json;
using RigCheck.Remote;

namespace RigCheck.Core.Checks;

/// <summary>Local benchmark history (next to the settings, i.e. on the USB stick in portable mode).</summary>
public static class BenchmarkDb
{
    private static readonly object Lock = new();
    private static string FilePath => Path.Combine(AppSettings.Folder, "benchmarks.json");

    public static List<BenchmarkSample> Load()
    {
        lock (Lock)
        {
            try { if (File.Exists(FilePath)) return JsonSerializer.Deserialize<List<BenchmarkSample>>(File.ReadAllText(FilePath), HubClient.Json) ?? new(); }
            catch { }
            return new();
        }
    }

    public static BenchmarkComparison AddAndCompare(BenchmarkSample s)
    {
        lock (Lock)
        {
            var all = Load();
            var cmp = BenchmarkMath.Compare(all, s);
            all.RemoveAll(x => x.RunId == s.RunId && x.Kind == s.Kind);
            all.Add(s);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(all.TakeLast(5000), HubClient.Json));
            }
            catch { }
            return cmp;
        }
    }
}
