using UsbGuard.Core;
using Xunit;

namespace UsbGuard.Tests;

public class SandboxSessionProbeTests
{
    const string Empty = """{"WindowsSandboxEnvironments":[]}""";
    const string Running = """{"WindowsSandboxEnvironments":[{"Id":"7759ccab-afee-46ee-93e5-cdef2bc1fb71"}]}""";

    [Fact]
    public async Task LiveCliSchemaDistinguishesEmptyFromExistingEnvironments()
    {
        Assert.Equal(SandboxSessionState.NoRunning, await Assess(new(0, Empty, "")));
        Assert.Equal(SandboxSessionState.Running, await Assess(new(0, Running, "")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("invalid")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("{\"WindowsSandboxEnvironments\":null}")]
    [InlineData("{\"WindowsSandboxEnvironments\":[{}]}")]
    [InlineData("{\"WindowsSandboxEnvironments\":[{\"Id\":\"invalid\"}]}")]
    [InlineData("{\"WindowsSandboxEnvironments\":[],\"WindowsSandboxEnvironments\":[]}")]
    public async Task MalformedAndUnknownResponsesNeverMeanNoRunning(string output) =>
        Assert.Equal(SandboxSessionState.Unknown, await Assess(new(0, output, "")));

    [Fact]
    public async Task ExitErrorsStderrAndAccessFailuresNeverFallBackToLegacy()
    {
        Assert.Equal(SandboxSessionState.Unknown, await Assess(new(1, Empty, "")));
        Assert.Equal(SandboxSessionState.Unknown, await Assess(new(0, Empty, "access denied")));
        Assert.Equal(SandboxSessionState.Unknown, await SandboxSessionProbe.AssessCliAsync(
            _ => throw new System.ComponentModel.Win32Exception(5), TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public async Task TimedOutProbeNeverMeansNoRunning()
    {
        var stuck = new TaskCompletionSource<SandboxCliResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        Assert.Equal(SandboxSessionState.Unknown, await SandboxSessionProbe.AssessCliAsync(
            _ => stuck.Task, TimeSpan.FromMilliseconds(30)));
    }

    [Theory]
    [InlineData(22631, false, 0)]
    [InlineData(22631, true, 1)]
    [InlineData(26100, false, 2)]
    [InlineData(26200, true, 2)]
    public void LegacyFallbackOnlyAppliesToPrePackagedWindows(int build, bool running, int expected) =>
        Assert.Equal((SandboxSessionState)expected, SandboxSessionProbe.ReadLegacyState(build, () => running));

    static Task<SandboxSessionState> Assess(SandboxCliResult reply) =>
        SandboxSessionProbe.AssessCliAsync(_ => Task.FromResult(reply), TimeSpan.FromSeconds(1));
}
