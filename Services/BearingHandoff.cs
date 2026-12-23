using System.Globalization;

namespace MechanicalCalculatorWeb.Services;

/// <summary>
/// One bearing's load on its way from the shaft calculator to a bearing calculator.
///
/// It travels in the same URL fragment as a shared calculation, but it is not one: no bearing
/// has been chosen yet, so the receiving page fills in the loads and waits on the form instead
/// of calculating.
/// </summary>
public sealed record BearingHandoff(string Name, ShaftBearingType Type, double Radial, double Axial, double Speed, double Seat, double OtherRadial)
{
    /// <summary>The calculator that takes this type, or null where there is none: self-aligning bearings.</summary>
    public string? Module => Type switch
    {
        ShaftBearingType.DeepGrooveBall => "ball-bearing",
        ShaftBearingType.CylindricalRoller or ShaftBearingType.TaperedRoller => "roller-bearing",
        _ => null
    };

    /// <summary>One for each bearing, after a run. With three bearings no single one is "the other", so its force stays 0.</summary>
    public static IEnumerable<BearingHandoff> From(ShaftEngine e) => e.Bearings.Select(b => new BearingHandoff(b.Name, b.Type,
        // Whole newtons, as the shaft page prints them.
        Math.Round(b.Reaction.Radial), Math.Round(Math.Abs(b.Reaction.Axial)), e.Speed, e.SmallerDiameterAt(b.Position),
        e.Bearings.Count == 2 ? Math.Round(e.Bearings.Single(o => o.Name != b.Name).Reaction.Radial) : 0));

    public CalculationState Write() => new CalculationState(Module ?? "")
        .Set("shaft", Name)
        .Set("type", Type switch { ShaftBearingType.TaperedRoller => "Tapered", ShaftBearingType.CylindricalRoller => "Cylindrical", _ => "DeepGroove" })
        .Set("Fr", Radial).Set("Fa", Axial).Set("nrpm", Speed)
        .Set("seat", Seat).Set("Fro", OtherRadial);

    /// <summary>Null for an ordinary shared link.</summary>
    public static BearingHandoff? Read(CalculationState s)
    {
        string name = s.GetString("shaft");
        if (name is not ("A" or "B" or "C")) return null;
        var type = s.GetString("type") switch
        {
            "Tapered" => ShaftBearingType.TaperedRoller,
            "Cylindrical" => ShaftBearingType.CylindricalRoller,
            _ => ShaftBearingType.DeepGrooveBall
        };
        return new(name, type, s.GetDouble("Fr"), s.GetDouble("Fa"), s.GetDouble("nrpm"), s.GetDouble("seat"), s.GetDouble("Fro"));
    }

    /// <summary>
    /// What the reader has to know before pressing Calculate, for the bearing kind and the bore
    /// now selected on the page. <paramref name="kind"/> is that page's own type name.
    /// </summary>
    public IEnumerable<string> Notes(string kind, double? selectedBore)
    {
        static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        yield return selectedBore is not { } bore ? $"The shaft is {N(Seat)} mm thick there, so look for a bearing with that bore."
            : Math.Abs(bore - Seat) > 0.01 ? $"The selected bearing has a bore of {N(bore)} mm, but the shaft is {N(Seat)} mm thick there."
            : $"The bore of the selected bearing fits the shaft, {N(Seat)} mm.";
        if (kind == "Cylindrical" && Axial > 0)
            yield return $"The shaft also puts {N(Axial)} N of axial force on this bearing. An NU cylindrical roller bearing carries none, so the force is left out here. Use another bearing type, or let the other bearing take the axial force.";
        if (kind is "Tapered" or "AngularContact")
            yield return $"The axial force of {N(Axial)} N comes from the loads on the shaft alone. {(OtherRadial > 0 ? $"If the other bearing is of this type too, it adds an axial force of its own; it carries {N(OtherRadial)} N radially." : "If another bearing on the shaft is of this type too, it adds an axial force of its own.")} Work out the pair first and correct the axial load.";
        if (!(Speed > 0))
            yield return "The shaft calculation had no speed. Enter it here.";
    }
}
