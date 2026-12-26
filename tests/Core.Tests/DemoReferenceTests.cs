using System.Globalization;
using IRacingOverlay.Core;
using IRacingOverlay.Sdk;
using Xunit;

namespace IRacingOverlay.Tests;

/// <summary>Vergleich mit Werten aus dem Python-Original (tests/referenzwerte.py).</summary>
public class DemoReferenceTests
{
    [Fact]
    public void DemoDatenWieImPythonOriginal()
    {
        string[] lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "demo_gang.csv"));
        Assert.Equal(401, lines.Length);
        foreach (string line in lines.Skip(1))
        {
            double[] v = line.Split(',').Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            CarFrame f = DemoSource.At(v[0]);
            Assert.Equal((int)v[1], f.Gear);
            Assert.Equal(v[2], f.Kmh!.Value, 6);
            Assert.Equal(v[3], f.Rpm!.Value, 6);
            Assert.Equal(v[4], f.ShiftRpm);
            Assert.Equal(v[5], f.Tc);
            Assert.Equal(v[6], f.Abs);
            Assert.Equal(v[7] == 1, f.TcActive);
            Assert.Equal(v[8] == 1, f.AbsActive);
        }
    }
}
