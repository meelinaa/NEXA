using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using NEXA.Application.Abstractions;
using NEXA.Domain.Profiles;
using Serilog;

namespace NEXA.Application.Profiles;

/// <summary>
/// Chooses the profile of the program in front.
/// <para>
/// <b>Never in the middle of a gesture:</b> The profile only changes while no gesture is in progress. A gesture that
/// started in one program ends with the profile of that program.
/// </para>
/// </summary>
public sealed class ProfileSelector
{
    private static readonly ILogger Logger = Log.ForContext<ProfileSelector>();

    private readonly IForegroundApp _foreground;
    private readonly FrozenDictionary<string, AppProfile> _profiles;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProfileSelector"/> class.
    /// </summary>
    /// <param name="foreground">Tells which program is in front.</param>
    /// <param name="profiles">The profiles. Each program may only have one.</param>
    /// <exception cref="ArgumentException">Two profiles are for the same program.</exception>
    public ProfileSelector(IForegroundApp foreground, IEnumerable<AppProfile> profiles)
    {
        _foreground = foreground;
        List<AppProfile> list = [.. profiles];
        string? twice = list.GroupBy(profile => profile.App, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1)?.Key;
        if (twice != null)
        {
            throw new ArgumentException($"There are two profiles for {twice}. Each program may only have one.", nameof(profiles));
        }

        _profiles = list.ToFrozenDictionary(profile => profile.App, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Gets the profile that applies now.
    /// </summary>
    public AppProfile Current { get; private set; } = AppProfile.Default;

    /// <summary>
    /// Gets the names of all programs with a profile.
    /// </summary>
    public IEnumerable<string> Apps => _profiles.Keys;

    /// <summary>
    /// Chooses the profile of the program in front.
    /// </summary>
    /// <param name="isIdle">Whether no gesture is in progress. Otherwise, the profile stays as it is.</param>
    /// <returns><c>true</c> if the profile has changed.</returns>
    public bool Update(bool isIdle)
    {
        if (!isIdle)
        {
            return false;
        }

        string app = AppProfile.NormalizeApp(_foreground.ProcessName);
        AppProfile next = _profiles.GetValueOrDefault(app) ?? AppProfile.Default;
        if (ReferenceEquals(next, Current))
        {
            return false;
        }

        Current = next;
        Logger.Information("Profile: {App}", next == AppProfile.Default ? "default" : next.App);
        return true;
    }
}
