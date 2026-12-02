using System.Collections.Generic;

namespace NEXA.Domain.Practice;

/// <summary>
/// How often each exercise of the practice worked, and how fast. It stays on the PC of the user.
/// </summary>
/// <param name="Exercises">The results for each exercise, by its name.</param>
public sealed record PracticeResults(Dictionary<string, ExerciseResult> Exercises)
{
    /// <summary>
    /// Creates empty results.
    /// </summary>
    /// <returns>The results without any exercise.</returns>
    public static PracticeResults Empty() => new([]);

    /// <summary>
    /// Adds a successful try.
    /// </summary>
    /// <param name="exercise">The name of the exercise.</param>
    /// <param name="milliseconds">How long the try took.</param>
    public void Add(string exercise, long milliseconds)
    {
        ExerciseResult previous = Exercises.GetValueOrDefault(exercise) ?? new ExerciseResult(0, long.MaxValue);
        Exercises[exercise] = new ExerciseResult(previous.Successes + 1, System.Math.Min(previous.BestMilliseconds, milliseconds));
    }
}

/// <summary>
/// The results of one exercise.
/// </summary>
/// <param name="Successes">How often it worked.</param>
/// <param name="BestMilliseconds">The fastest try.</param>
public sealed record ExerciseResult(int Successes, long BestMilliseconds);
