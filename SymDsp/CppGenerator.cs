using System;
using System.Collections.Generic;
using System.Text;
using ComputerAlgebra;

namespace SymDsp
{
    public class CppExpressionVisitor : ExpressionVisitor<string>
    {
        protected override string VisitConstant(Constant c) => FormatDouble((double)c);
        protected override string VisitVariable(Variable v) => v.Name;
        protected override string VisitSum(Sum s) => "(" + string.Join(" + ", s.Terms.Select(Visit)) + ")";
        protected override string VisitProduct(Product p) => "(" + string.Join(" * ", p.Terms.Select(Visit)) + ")";

        protected override string VisitPower(Power p)
        {
            if (p.Right is Constant c)
            {
                double exp = (double)c;
                if (exp == -1.0) return $"(1.0 / {Visit(p.Left)})";
                if (exp == 2.0)
                {
                    string baseStr = Visit(p.Left);
                    return $"({baseStr} * {baseStr})";
                }
            }
            return $"std::pow({Visit(p.Left)}, {Visit(p.Right)})";
        }

        protected override string VisitCall(Call c)
        {
            var args = c.Arguments.Select(Visit).ToArray();
            return c.Target.Name switch
            {
                "Select" => $"(({args[0]} > 0.5) ? {args[1]} : {args[2]})",
                "Gt" => $"(({args[0]} > {args[1]}) ? 1.0 : 0.0)",
                "Lt" => $"(({args[0]} < {args[1]}) ? 1.0 : 0.0)",
                "Ge" => $"(({args[0]} >= {args[1]}) ? 1.0 : 0.0)",
                "Le" => $"(({args[0]} <= {args[1]}) ? 1.0 : 0.0)",
                _ => $"std::{c.Target.Name.ToLowerInvariant()}({string.Join(", ", args)})"
            };
        }

        private static string FormatDouble(double val)
        {
            string str = val.ToString("G17");
            return str.Contains('.') || str.Contains('E') || str.Contains('e') ? str : str + ".0";
        }

        protected override string VisitUnknown(Expression E)
        {
            throw new NotImplementedException();
        }
    }

    public static class CppEmitter
    {
        public static string EmitClass(string className, DspGraph graph, LoweredDspProgram program)
        {
            var visitor = new CppExpressionVisitor();
            var sb = new StringBuilder();

            sb.AppendLine("#pragma once");
            sb.AppendLine("#include <algorithm>");
            sb.AppendLine("#include <cmath>");
            sb.AppendLine("#include <numbers>");
            sb.AppendLine();
            sb.AppendLine($"class {className}");
            sb.AppendLine("{");
            sb.AppendLine("private:");
            sb.AppendLine("    double sampleRate = 48000.0;");
            foreach (var s in graph.States)
                sb.AppendLine($"    double {s.Var.Name} = {s.InitialValue:G17};");

            sb.AppendLine();
            sb.AppendLine("public:");

            foreach (var p in graph.Parameters)
                sb.AppendLine($"    double {p.Name} = {p.DefaultValue:G17}; // [{p.Min:G17}, {p.Max:G17}]");

            sb.AppendLine();
            sb.AppendLine($"    static constexpr int NumParameters = {graph.Parameters.Count};");
            sb.AppendLine("    void SetParameter(int index, double value)");
            sb.AppendLine("    {");
            sb.AppendLine("        switch (index)");
            sb.AppendLine("        {");
            int paramIdx = 0;
            foreach (var p in graph.Parameters)
            {
                sb.AppendLine($"            case {paramIdx++}: {p.Name} = value; break;");
            }
            sb.AppendLine("        }");
            sb.AppendLine("    }");
            sb.AppendLine();

            sb.AppendLine("    void Prepare(double newSampleRate)");
            sb.AppendLine("    {");
            sb.AppendLine("        sampleRate = newSampleRate;");
            sb.AppendLine("    }");
            sb.AppendLine();
            sb.AppendLine("    void Process(const float* in, float* out, int numSamples)");
            sb.AppendLine("    {");

            // 1. Hoisted control-rate assignments (run once per block)
            foreach (var arrow in program.BlockRateAssignments)
                sb.AppendLine($"        const double {arrow.Left} = {visitor.Visit(arrow.Right)};");

            if (program.BlockRateAssignments.Count > 0)
                sb.AppendLine();

            sb.AppendLine("        for (int i = 0; i < numSamples; ++i)");
            sb.AppendLine("        {");
            sb.AppendLine("            const double inSample = static_cast<double>(in[i]);");

            // 2. Deduplicated audio-rate assignments
            foreach (var arrow in program.AudioRateAssignments)
                sb.AppendLine($"            const double {arrow.Left} = {visitor.Visit(arrow.Right)};");

            sb.AppendLine($"            const double outSample = {visitor.Visit(program.OutputExpression)};");

            // 3. State updates (z^-1)
            foreach (var arrow in program.StateUpdates)
                sb.AppendLine($"            {arrow.Left} = {visitor.Visit(arrow.Right)};");

            sb.AppendLine("            out[i] = static_cast<float>(outSample);");
            sb.AppendLine("        }");
            sb.AppendLine("    }");
            sb.AppendLine("};");
            return sb.ToString();
        }
    }
}
