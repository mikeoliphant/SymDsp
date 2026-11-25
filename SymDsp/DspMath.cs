using System;
using System.Collections.Generic;
using System.Text;
using ComputerAlgebra;

namespace SymDsp
{
    public static class DspMath
    {
        public static Signal Sin(Signal x) => new(Call.New("Sin", x.Expr));
        public static Signal Cos(Signal x) => new(Call.New("Cos", x.Expr));
        public static Signal Tanh(Signal x) => new(Call.New("Tanh", x.Expr));
        public static Signal Exp(Signal x) => new(Call.New("Exp", x.Expr));
        public static Signal Log(Signal x) => new(Call.New("Log", x.Expr));
        public static Signal Sqrt(Signal x) => new(Call.New("Sqrt", x.Expr));
        public static Signal Abs(Signal x) => new(Call.New("Abs", x.Expr));
        public static Signal Floor(Signal x) => new(Call.New("Floor", x.Expr));

        public static Signal Min(Signal a, Signal b) => new(Call.New("Min", a.Expr, b.Expr));
        public static Signal Max(Signal a, Signal b) => new(Call.New("Max", a.Expr, b.Expr));

        // Branchless conditional: condition > 0.5 ? whenTrue : whenFalse
        public static Signal Select(Signal condition, Signal whenTrue, Signal whenFalse) =>
            new(Call.New("Select", condition.Expr, whenTrue.Expr, whenFalse.Expr));
    }
}
