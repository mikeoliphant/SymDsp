using System.Text;
using ComputerAlgebra;
using Constant = ComputerAlgebra.Constant;
using Expression = ComputerAlgebra.Expression;

namespace SymDsp;

internal class Program
{
    private static void Main()
    {
        var graph = new DspGraph();
        var cutoff = graph.Param("cutoffHz");

        // 1-pole lowpass coefficient
        Signal g = (Math.PI * cutoff) / graph.SampleRate;
        Signal alpha = g / (1.0 + g);

        // Stateful 1-pole filter
        var lpState = graph.CreateState("lpState", 0.0);
        Signal filtered = lpState.Read() + alpha * (graph.Input - lpState.Read());
        lpState.Write(filtered);

        // Algebraic test: dead branch and identity should vanish
        Signal output = (filtered * 1.0) + (0.0 * graph.Input);

        // 1. Run backend-agnostic CSE & rate-hoisting pass
        var lowered = DspOptimizer.Lower(
            graph,
            output.Expr,
            audioRateInputs: new[] { (Variable)graph.Input.Expr });

        // 2. Emit C++ from the lowered IR
        string cppCode = CppEmitter.EmitClass("OnePoleLowpass", graph, lowered);
        File.WriteAllText("OnePoleLowpass.hpp", cppCode);
        Console.WriteLine(cppCode);
    }
}
