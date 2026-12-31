namespace MechanicalCalculatorWeb.Services;

/// <summary>
/// One dimension of a cross-section as a form field. The ids are those that SectionDrawing marks,
/// the keys are what a shared link carries.
/// </summary>
public sealed record SectionDimension(string Id, string Key, string Label, Func<double> Get, Action<double> Set)
{
    /// <summary>What the shape of <paramref name="s"/> is dimensioned by.</summary>
    public static IReadOnlyList<SectionDimension> Of(MomentOfInertiaEngine s) => s.SelectedShape switch
    {
        ShapeType.Rectangle => new SectionDimension[]
        {
            new("dim-width-b", "b", "Width (b)", () => s.Width, v => s.Width = v),
            new("dim-height-h", "h", "Height (h)", () => s.Height, v => s.Height = v)
        },
        ShapeType.HollowRectangle => new SectionDimension[]
        {
            new("dim-outer-width-b", "b", "Outer width (b)", () => s.Width, v => s.Width = v),
            new("dim-outer-height-h", "h", "Outer height (h)", () => s.Height, v => s.Height = v),
            new("dim-inner-width-bi", "bi", "Inner width (b<sub>i</sub>)", () => s.InnerWidth, v => s.InnerWidth = v),
            new("dim-inner-height-hi", "hi", "Inner height (h<sub>i</sub>)", () => s.InnerHeight, v => s.InnerHeight = v)
        },
        ShapeType.Circle => new SectionDimension[]
        {
            new("dim-diameter-d", "d", "Diameter (d)", () => s.Diameter, v => s.Diameter = v)
        },
        ShapeType.HollowCircle => new SectionDimension[]
        {
            new("dim-outer-diameter-d", "d", "Outer diameter (d)", () => s.Diameter, v => s.Diameter = v),
            new("dim-inner-diameter-di", "di", "Inner diameter (d<sub>i</sub>)", () => s.InnerDiameter, v => s.InnerDiameter = v)
        },
        ShapeType.IBeam => new SectionDimension[]
        {
            new("dim-flange-width-bf", "b", "Flange width (b<sub>f</sub>)", () => s.FlangeWidth, v => s.FlangeWidth = v),
            new("dim-total-height-h", "h", "Total height (h)", () => s.TotalHeight, v => s.TotalHeight = v),
            new("dim-flange-thickness-tf", "tf", "Flange thickness (t<sub>f</sub>)", () => s.FlangeThickness, v => s.FlangeThickness = v),
            new("dim-web-thickness-tw", "tw", "Web thickness (t<sub>w</sub>)", () => s.WebThickness, v => s.WebThickness = v)
        },
        ShapeType.CChannel => new SectionDimension[]
        {
            new("dim-width-b", "b", "Width (b)", () => s.ChannelWidth, v => s.ChannelWidth = v),
            new("dim-height-h", "h", "Height (h)", () => s.ChannelHeight, v => s.ChannelHeight = v),
            new("dim-flange-thickness-tf", "tf", "Flange thickness (t<sub>f</sub>)", () => s.ChannelFlangeThickness, v => s.ChannelFlangeThickness = v),
            new("dim-web-thickness-tw", "tw", "Web thickness (t<sub>w</sub>)", () => s.ChannelWebThickness, v => s.ChannelWebThickness = v)
        },
        ShapeType.TSection => new SectionDimension[]
        {
            new("dim-flange-width-bf", "b", "Flange width (b<sub>f</sub>)", () => s.TFlangeWidth, v => s.TFlangeWidth = v),
            new("dim-total-height-h", "h", "Total height (h)", () => s.THeight, v => s.THeight = v),
            new("dim-flange-thickness-tf", "tf", "Flange thickness (t<sub>f</sub>)", () => s.TFlangeThickness, v => s.TFlangeThickness = v),
            new("dim-stem-thickness-tw", "tw", "Stem thickness (t<sub>w</sub>)", () => s.TStemThickness, v => s.TStemThickness = v)
        },
        _ => new SectionDimension[]
        {
            new("dim-horizontal-leg-width-b", "b", "Horizontal leg width (b)", () => s.LegWidth, v => s.LegWidth = v),
            new("dim-vertical-leg-height-h", "h", "Vertical leg height (h)", () => s.LegHeight, v => s.LegHeight = v),
            new("dim-leg-thickness-t", "t", "Leg thickness (t)", () => s.LegThickness, v => s.LegThickness = v)
        }
    };
}
