using AudioPlugSharp;
using AudioPlugSharpUILayout;

namespace SymDsp.AudioPlugSharp;

public abstract class SymDspPlugin<TEffect> : AudioPluginUILayout
    where TEffect : DspEffect, new()
{
    private readonly DspGraph graph;
    private readonly JitDspInstance jit;
    private FloatAudioIOPort monoInput = null!;
    private FloatAudioIOPort monoOutput = null!;
    private float[] inScratch = Array.Empty<float>();
    private float[] outScratch = Array.Empty<float>();

    protected SymDspPlugin()
    {
        Company = "SymDsp";
        Website = "https://github.com";
        Contact = "";
        PluginName = typeof(TEffect).Name;
        PluginCategory = "Fx";
        PluginVersion = "1.0.0";

        // Derived from the effect's full type name, so renaming or moving the effect class changes the ID
        // and DAW sessions lose the plugin. To keep an ID across renames, set PluginID in the derived
        // plugin's constructor.
        PluginID = StablePluginId.FromName(typeof(TEffect).FullName ?? typeof(TEffect).Name);
        //HasUserInterface = false; // Uses DAW host's generic parameter sliders

        // Build, lower, and JIT-compile the DSP graph once at plugin startup
        var (graph, lowered) = DspCompiler.BuildAndLower<TEffect>();
        this.graph = graph;
        jit = LinqJitRunner.Compile(graph, lowered);
    }

    public override void Initialize()
    {
        base.Initialize();

        InputPorts = new[] { monoInput = new FloatAudioIOPort("Mono Input", EAudioChannelConfiguration.Mono) };
        OutputPorts = new[] { monoOutput = new FloatAudioIOPort("Mono Output", EAudioChannelConfiguration.Mono) };

        // Auto-register every Param(...) declared in DspEffect.Build()
        foreach (var p in graph.Parameters)
        {
            AddParameter(new AudioPluginParameter
            {
                ID = p.Name,
                Name = p.Name,
                MinValue = p.Min,
                MaxValue = p.Max,
                DefaultValue = p.DefaultValue
            });
        }

        jit.Prepare(Host.SampleRate);

        AllocateScratchBuffers(Host.MaxAudioBufferSize);
    }

    public override void SetMaxAudioBufferSize(uint maxSamples, EAudioBitsPerSample bitsPerSample)
    {
        AllocateScratchBuffers(maxSamples);

        base.SetMaxAudioBufferSize(maxSamples, bitsPerSample);
    }

    private void AllocateScratchBuffers(uint maxSamples)
    {
        if (inScratch.Length < maxSamples)
        {
            inScratch = new float[maxSamples];
            outScratch = new float[maxSamples];
        }
    }


    public override void Process()
    {
        base.Process();
        Host.ProcessAllEvents(); // Updates parameter values from DAW automation/UI

        // Sync current DAW parameter values into JitDspInstance
        foreach (var p in graph.Parameters)
        {
            jit.SetParameter(p.Name, GetParameter(p.Name).ProcessValue);
        }

        ReadOnlySpan<float> inSamples = monoInput.GetAudioBuffer(0);
        Span<float> outSamples = monoOutput.GetAudioBuffer(0);
        int len = inSamples.Length;

        inSamples.CopyTo(inScratch);

        jit.Process(inScratch, outScratch, len);

        outScratch.AsSpan(0, len).CopyTo(outSamples);
    }
}
