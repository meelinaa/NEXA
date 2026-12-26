using System;
using System.Globalization;
using System.Reflection;
using Xunit.v3;

namespace NEXA.Tests.Fakes;

/// <summary>
/// Runs tests in a region whose numbers contain characters that OpenCV cannot draw. For example, Persian and Arabic
/// regions use this decimal separator, and Swedish and Norwegian ones use this minus sign.
/// <para>
/// NEXA ignores the region of Windows. If a text still contains such characters, it must not stop NEXA or a gesture.
/// </para>
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class UnusualNumbersAttribute : BeforeAfterTestAttribute
{
    private CultureInfo? _previous;

    /// <inheritdoc/>
    public override void Before(MethodInfo methodUnderTest, IXunitTest test)
    {
        _previous = CultureInfo.CurrentCulture;

        CultureInfo culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = "\u066B";
        culture.NumberFormat.NegativeSign = "\u2212";
        CultureInfo.CurrentCulture = culture;
    }

    /// <inheritdoc/>
    public override void After(MethodInfo methodUnderTest, IXunitTest test)
    {
        CultureInfo.CurrentCulture = _previous!;
    }
}
