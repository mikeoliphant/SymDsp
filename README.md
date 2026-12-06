# SymDsp

SymDsp is a C#-based signal processing framework that uses a computer algebra (CAS) system. To generated optimized C++ and C# code.

## Inspirations

SymDsp was inspired by two other projects I have worked on: [Faust](https://github.com/grame-cncm/faust) (I did the C# code generation) and [LiveSPICE](https://github.com/dsharlet/LiveSPICE) (I did the VST implementation,
and have a successor project to it in [SpiceForge](https://github.com/mikeoliphant/SpiceForge).

SymDsp uses the same [ComputerAlgebra](https://github.com/dsharlet/ComputerAlgebra) system as LiveSPICE/SpiceForge, and it functions much like Faust.

The main difference between SymDsp and Faust is the language. Faust is a custom, functional language for describing signal flow. SymDsp does something similar, but lives inside the familiar
language framework of C#.
