using SymDsp.AudioPlugSharp;
using SymDsp.Examples;

namespace SymDsp.Tests;

public class PluginIdTests
{
    /// <summary>
    /// Pinned on purpose. DAW sessions store this ID, so if this test fails, the way IDs are derived has
    /// changed, and existing sessions will no longer find the plugin.
    /// </summary>
    [Fact]
    public void ExamplePluginIdIsPinned()
    {
        Assert.Equal(0x2FCF6A1E600B606DUL, new MultibandNoiseGatePlugin().PluginID);
    }

    private class MultibandNoiseGatePlugin : SymDspPlugin<MultibandNoiseGate>
    {
    }
}
