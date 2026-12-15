using UsbGuard.Core;
using Xunit;

namespace UsbGuard.Tests;

public class EnvironmentCheckTests
{
    static readonly EnvironmentSnapshot Good = new(new Version(10, 0, 26100), "X64", "Enterprise",
        SandboxInstalled: true, DefenderFound: true, WorkerFilesPresent: true,
        WorkerRuntimeFound: true, DataFoldersWritable: true);

    static CheckItem Item(EnvironmentReport report, string id) => report.Items.Single(item => item.Id == id);

    [Fact]
    public void ReadyMachinePassesEverything()
    {
        var report = EnvironmentCheck.Evaluate(Good);
        Assert.False(report.HasIssues);
        Assert.False(report.HasFailures);
        Assert.True(report.SandboxReady);
    }

    [Fact]
    public void MissingSandboxBlocksOpeningButKeepsOtherChecks()
    {
        var report = EnvironmentCheck.Evaluate(Good with { SandboxInstalled = false });
        Assert.False(report.SandboxReady);
        Assert.Equal(CheckState.Fail, Item(report, "sandbox").State);
        Assert.Equal(CheckState.Pass, Item(report, "defender").State);
        Assert.Equal(CheckState.Pass, Item(report, "worker").State);
    }

    [Theory]
    [InlineData("Core")]
    [InlineData("CoreSingleLanguage")]
    [InlineData("CoreN")]
    public void HomeEditionExplainsSandboxIsNotOffered(string edition)
    {
        var report = EnvironmentCheck.Evaluate(Good with { SandboxInstalled = false, EditionId = edition });
        Assert.Contains("Windows Home", Item(report, "sandbox").Detail);
    }

    [Fact]
    public void ProEditionWithoutSandboxPointsToWindowsFeatures()
    {
        var report = EnvironmentCheck.Evaluate(Good with { SandboxInstalled = false, EditionId = "Professional" });
        Assert.Contains("Windows Features", Item(report, "sandbox").Detail);
        Assert.DoesNotContain("Windows Home", Item(report, "sandbox").Detail);
    }

    [Fact]
    public void OldWindowsBuildFails()
    {
        var report = EnvironmentCheck.Evaluate(Good with { OsVersion = new Version(10, 0, 18363) });
        Assert.Equal(CheckState.Fail, Item(report, "os").State);
    }

    [Fact]
    public void MinimumBuildPasses()
    {
        var report = EnvironmentCheck.Evaluate(Good with { OsVersion = new Version(10, 0, EnvironmentCheck.MinimumBuild) });
        Assert.Equal(CheckState.Pass, Item(report, "os").State);
    }

    [Fact]
    public void NonX64OnlyWarns()
    {
        var report = EnvironmentCheck.Evaluate(Good with { Architecture = "Arm64" });
        Assert.Equal(CheckState.Warn, Item(report, "arch").State);
        Assert.False(report.HasFailures);
        Assert.True(report.HasIssues);
        Assert.True(report.SandboxReady);
    }

    [Fact]
    public void MissingDefenderFails()
    {
        var report = EnvironmentCheck.Evaluate(Good with { DefenderFound = false });
        Assert.Equal(CheckState.Fail, Item(report, "defender").State);
        Assert.True(report.SandboxReady);
    }

    [Fact]
    public void MissingWorkerFilesIsReportedBeforeRuntime()
    {
        var report = EnvironmentCheck.Evaluate(Good with { WorkerFilesPresent = false, WorkerRuntimeFound = false });
        Assert.Contains("Giải nén lại", Item(report, "worker").Detail);
    }

    [Fact]
    public void MissingRuntimeFailsWorkerCheck()
    {
        var report = EnvironmentCheck.Evaluate(Good with { WorkerRuntimeFound = false });
        Assert.Equal(CheckState.Fail, Item(report, "worker").State);
        Assert.Contains(".NET 8 Desktop Runtime", Item(report, "worker").Detail);
    }

    [Fact]
    public void UnwritableDataFolderFails()
    {
        var report = EnvironmentCheck.Evaluate(Good with { DataFoldersWritable = false });
        Assert.Equal(CheckState.Fail, Item(report, "data").State);
    }

    [Fact]
    public void TextListsEveryCheckWithItsState()
    {
        string text = EnvironmentCheck.Evaluate(Good with { DefenderFound = false }).ToText();
        Assert.Equal(6, text.Split('\n').Length);
        Assert.Contains("[Lỗi] Microsoft Defender", text);
        Assert.Contains("[Đạt] Windows Sandbox", text);
    }
}
