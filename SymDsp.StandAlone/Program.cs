using AudioPlugSharpStandalone;
using SymDsp.Examples;
using SymDsp.AudioPlugSharp;

public class MultibandNoiseGatePlugin : SymDspPlugin<MultibandNoiseGate>
{
}

internal class Program
{
    [STAThread]
    private static void Main()
    {
        StandaloneHost.ForPlugin<MultibandNoiseGatePlugin>().Run();
    }
}