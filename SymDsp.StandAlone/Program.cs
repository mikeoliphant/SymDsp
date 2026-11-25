using AudioPlugSharpStandalone;
using SymDsp.Examples;
using SymDsp.AudioPlugSharp;

public class MultibandNoiseGatelugin : SymDspPlugin<MultibandNoiseGate>
{
}

internal class Program
{
    [STAThread]
    private static void Main()
    {
        StandaloneHost.ForPlugin<MultibandNoiseGatelugin>().Run();
    }
}