using System.Globalization;
using IRacingOverlay.Core;
using IRacingOverlay.Sdk;
using Xunit;

namespace IRacingOverlay.Tests;

public class GearViewTests
{
    [Theory]
    [InlineData(-1, "R")]
    [InlineData(0, "N")]
    [InlineData(null, "N")]
    [InlineData(6, "6")]
    public void Gang(int? gear, string expected) => Assert.Equal(expected, GearView.GearText(gear));

    [Theory]
    [InlineData(7425.0, 7900.0, ShiftState.Normal)]
    [InlineData(7427.0, 7900.0, ShiftState.Soon)]
    [InlineData(7900.0, 7900.0, ShiftState.Now)]
    [InlineData(9000.0, null, ShiftState.Normal)]
    [InlineData(null, 7900.0, ShiftState.Normal)]
    public void Schaltpunkt(double? rpm, double? shift, ShiftState expected) =>
        Assert.Equal(expected, GearView.ShiftOf(rpm, shift));

    [Theory]
    [InlineData(null, "–")]
    [InlineData(5.0, "5")]
    [InlineData(4.999, "5")]
    [InlineData(2.5, "2.5")]
    [InlineData(double.NaN, "–")]
    public void TcUndAbs(double? value, string expected) => Assert.Equal(expected, GearView.SettingText(value));

    [Theory]
    [InlineData(222.4, "222")]
    [InlineData(0.5, "0")]      // wie Python: zur geraden Zahl
    [InlineData(-0.2, "0")]
    [InlineData(null, "–")]
    public void Tempo(double? kmh, string expected) => Assert.Equal(expected, GearView.SpeedText(kmh));

    [Fact]
    public void PunktAlsDezimalzeichenAuchAufDeutschemWindows()
    {
        CultureInfo old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal("2.5", GearView.SettingText(2.5));
        }
        finally { CultureInfo.CurrentCulture = old; }
    }

    [Fact]
    public void LeereWerteStuerzenNichtAb() =>
        Assert.Equal(new GearView("N", ShiftState.Normal, "–", "–", "–", false, false), GearView.From(new CarFrame()));

    [Fact]
    public void DemoOutlap() =>
        Assert.Equal(new GearView("3", ShiftState.Normal, "80", "5", "3", false, false), GearView.From(DemoSource.At(1)));

    [Fact]
    public void DemoFahrt()
    {
        // t = 10: ph = 4/6, Gang 2+3, 90+126.67 km/h, 5200+1000 U/min, sin(13) = 0.42
        Assert.Equal(new GearView("5", ShiftState.Normal, "217", "5", "3", false, false), GearView.From(DemoSource.At(10)));
    }
}
