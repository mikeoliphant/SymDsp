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
    }
}
