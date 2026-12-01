using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Forms;
using AutoModPlugins.GUI;
using FluentAssertions;
using Xunit;

namespace AutoModTests;

public class BoxReportGeneratorTests_PerformancePreferences
{
    [Fact]
    public void Store_MissingInvalidAndValidSettingsAreHandled()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(dir.FullName, "report.json");
            ReportPerformancePreferencesStore.Load(path, out var warning).Should().Be(ReportPerformancePreferences.Default);
            warning.Should().BeNull();
            var settings = new ReportPerformancePreferences(ReportPerformanceProfile.LowMemory, 700);
            ReportPerformancePreferencesStore.Save(path, settings);
            ReportPerformancePreferencesStore.Load(path, out warning).Should().Be(settings);
            warning.Should().BeNull();
            ReportPerformancePreferencesStore.Save(path, ReportPerformancePreferences.Default);
            ReportPerformancePreferencesStore.Load(path, out warning).Should().Be(ReportPerformancePreferences.Default);
            Directory.GetFiles(dir.FullName).Should().ContainSingle();
            File.WriteAllText(path, "{\"Profile\":99,\"PdfVolumeEntries\":-1}");
            ReportPerformancePreferencesStore.Load(path, out warning).Should().Be(ReportPerformancePreferences.Default);
            warning.Should().NotBeNullOrEmpty();
            File.WriteAllText(path, "{broken");
            ReportPerformancePreferencesStore.Load(path, out warning).Should().Be(ReportPerformancePreferences.Default);
            warning.Should().NotBeNullOrEmpty();
            File.WriteAllText(path, new string('x', 65537));
            ReportPerformancePreferencesStore.Load(path, out warning).Should().Be(ReportPerformancePreferences.Default);
            warning.Should().NotBeNullOrEmpty();
        }
        finally { dir.Delete(true); }
    }

    [Theory]
    [InlineData(1.0f)]
    [InlineData(1.25f)]
    [InlineData(1.5f)]
    [InlineData(2.0f)]
    public void WindowsPage_LayoutAndExplicitSaveRoundTrip(float scale)
    {
        if (!OperatingSystem.IsWindows()) return;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var dir = Directory.CreateTempSubdirectory();
            try
            {
                var path = Path.Combine(dir.FullName, "report.json");
                using var form = new Form { ClientSize = new Size(560, 292) };
                using var tabs = new TabControl { Dock = DockStyle.Fill };
                using var page = new ReportPerformancePage(path);
                tabs.TabPages.Add(page);
                form.Controls.Add(tabs);
                form.CreateControl();
                tabs.CreateControl();
                page.CreateControl();
                form.Scale(new SizeF(scale, scale));
                form.PerformLayout();
                page.PerformLayout();
                var profile = (ComboBox)page.Controls.Find("CB_ReportPerformance", true).Single();
                var volume = (NumericUpDown)page.Controls.Find("NUD_PdfVolumeLimit", true).Single();
                var panel = (FlowLayoutPanel)page.Controls.Find("FLP_ReportPerformance", true).Single();
                panel.PerformLayout();
                page.Selection.Should().Be(ReportPerformancePreferences.Default);
                volume.Enabled.Should().BeFalse();
                page.SetSelection(new(ReportPerformanceProfile.LowMemory, 1200));
                panel.PerformLayout();
                volume.Enabled.Should().BeTrue();
                File.Exists(path).Should().BeFalse();
                profile.Width.Should().BePositive();
                volume.Bounds.Top.Should().BeGreaterThan(profile.Bounds.Bottom);
                panel.AutoScroll.Should().BeTrue();
                page.Controls.Find("B_SavePerformance", true).Should().ContainSingle();
                page.Controls.Find("B_ResetPerformance", true).Should().ContainSingle();
                page.SaveSelection().Should().BeTrue();
                using var reopened = new ReportPerformancePage(path);
                reopened.Selection.Should().Be(page.Selection);
                page.SetSelection(ReportPerformancePreferences.Default);
                reopened.Selection.Profile.Should().Be(ReportPerformanceProfile.LowMemory);
                page.SaveSelection().Should().BeTrue();
                using var reset = new ReportPerformancePage(path);
                reset.Selection.Should().Be(ReportPerformancePreferences.Default);
            }
            catch (Exception ex) { failure = ex; }
            finally { dir.Delete(true); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
