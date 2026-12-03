// fah-tray: Windows tray app for the local Folding@home client.
// Copyright (C) 2026 Gunnar René Øie
// SPDX-License-Identifier: GPL-3.0-or-later

using FahTray.Core;

namespace FahTray.Tests;

public class FormatTests
{
    [Theory]
    [InlineData(45, "45s")]
    [InlineData(185, "3m 05s")]
    [InlineData(20460, "5h 41m")]
    [InlineData(187200, "2d 04h")]
    public void Interval(double secs, string expected) => Assert.Equal(expected, Format.Interval(secs));

    [Theory]
    [InlineData(22560, "6 hours 16 mins")]
    [InlineData(250, "4 mins 10 secs")]
    [InlineData(61, "1 min 1 sec")]
    public void LongInterval(double secs, string expected) => Assert.Equal(expected, Format.LongInterval(secs));

    [Theory]
    [InlineData("5h 41m", 20460)]
    [InlineData("45s", 45)]
    [InlineData("1d 2h", 93600)]
    [InlineData("2.5 m", 150)]
    public void ParseInterval(string text, double expected) => Assert.Equal(expected, Format.ParseInterval(text));

    [Theory]
    [InlineData("")]
    [InlineData("soon")]
    [InlineData("5h later")]
    public void ParseIntervalRejectsJunk(string text) => Assert.Null(Format.ParseInterval(text));

    [Theory]
    [InlineData("NVIDIA GeForce GTX 1050 Ti", "GTX 1050 Ti")]
    [InlineData("AMD Radeon RX 580", "RX 580")]
    [InlineData("Intel Arc A770", "A770")]
    [InlineData("Ellesmere", "Ellesmere")]
    public void ShortGpuName(string full, string expected) => Assert.Equal(expected, Format.ShortGpuName(full));

    [Fact]
    public void Number() => Assert.Equal("2,481,203", Format.Number(2481203.4));
}
