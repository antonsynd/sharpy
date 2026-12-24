using System.Collections.Concurrent;
using System.Globalization;

namespace Sharpy.Compiler.Diagnostics;

internal sealed class OrderProbe : IDisposable
{
    [ThreadStatic]
    internal static int Reports;
    private static readonly ConcurrentDictionary<string, int> Seen = new();
    private readonly string _block;
    private readonly List<int> _hit = new();
    private int _line;
    private int _before = Reports;

    static OrderProbe()
    {
        var path = Environment.GetEnvironmentVariable("SLV_ORDER");
        if (path != null)
            AppDomain.CurrentDomain.ProcessExit += (_, _) => File.WriteAllLines(path, Seen.Select(s => s.Key + " " + s.Value.ToString(CultureInfo.InvariantCulture)));
    }

    private OrderProbe(string block) => _block = block;
    public static OrderProbe Start(string block) => new(block);

    public void At(int line)
    {
        Close();
        _line = line;
    }

    private void Close()
    {
        if (Reports != _before && _line != 0)
            _hit.Add(_line);
        _before = Reports;
    }

    public void Dispose()
    {
        Close();
        for (var i = 0; i < _hit.Count; i++)
        {
            Seen.AddOrUpdate("S " + _block + " " + _hit[i].ToString(CultureInfo.InvariantCulture), 1, (_, n) => n + 1);
            for (var j = i + 1; j < _hit.Count; j++)
                Seen.AddOrUpdate("P " + _block + " " + _hit[i].ToString(CultureInfo.InvariantCulture) + " " + _hit[j].ToString(CultureInfo.InvariantCulture), 1, (_, n) => n + 1);
        }
    }
}
