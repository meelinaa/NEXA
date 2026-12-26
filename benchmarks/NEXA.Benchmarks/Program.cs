using System;
using BenchmarkDotNet.Running;

namespace NEXA.Benchmarks;

/// <summary>
/// Entry point of the NEXA benchmarks.
/// </summary>
public static class Program
{
    public static void Main(string[] args)
    {
        Console.WriteLine("===============================================================");
        Console.WriteLine("    NEXA Engine - Micro-Benchmark & Performance Suite          ");
        Console.WriteLine("===============================================================");

        BenchmarkSwitcher switcher = BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly);

        if (args.Length == 0)
        {
            // By default, run all benchmarks or display switcher menu
            switcher.RunAll();
        }
        else
        {
            switcher.Run(args);
        }
    }
}
