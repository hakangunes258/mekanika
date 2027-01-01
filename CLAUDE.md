# Mekanika - Mechanical Engineering Calculator Web Application

## Project Overview
Mekanika is a web-based mechanical engineering calculator built with Blazor WebAssembly (.NET 10). It provides various calculation modules for mechanical engineers including interference fits, taper fits, key connections, bolt calculations, bearing life calculations, spring design, splines and gears.

**Technology Stack:**
- Frontend: Blazor WebAssembly (C#)
- Styling: Custom CSS
- PDF Generation: JavaScript (jsPDF)
- Target Framework: .NET 10.0 (LTS, supported to Nov 2028). Moved from .NET 8 in Dec 2026,
  after .NET 8's support ended on 10 Nov 2026 — and the packages had been pinned at 8.0.0,
  so the live site carried none of the 8.0.x security patches. The workflow's
  `setup-dotnet` and the four `Microsoft.AspNetCore.Components.*` packages (10.0.x) have to
  move together on the next bump.
  **The move took the live site down twice on 8 Dec 2026, and the cause is the CDN.**
  mekanika.org sits behind Cloudflare, which caches every static file for **four hours**
  (`max-age=14400`, `cf-cache-status: HIT`) while HTML is not cached (`DYNAMIC`). On .NET 10
  `blazor.boot.json` is gone and the boot manifest — every assembly's fingerprinted name —
  is inlined into `dotnet.js`. So an unfingerprinted `blazor.webassembly.js` or `dotnet.js`
  is a file whose *contents* change on every deploy under a name the edge keeps for four
  hours: first the .NET 8 `blazor.webassembly.js` asked for `blazor.boot.json`, then the
  previous build's `dotnet.js` asked for a `MechanicalCalculatorWeb.<hash>.wasm` that no
  longer existed. Both looked like a page that never leaves its static content.
  **The fix is `<OverrideHtmlAssetPlaceholders>` in the csproj**, the .NET 10 template's own
  mechanism: `index.html` carries `<link rel="preload" id="webassembly" />`, an empty
  `<script type="importmap">` and `blazor.webassembly#[.{fingerprint}].js`, and the build
  fills in fingerprinted names for both files, so each deploy's HTML points at files no
  cache has seen. `generate-static-pages.mjs` carries the published tag over as written.
  **Never put an unfingerprinted framework file back in `index.html`**, and do not trust a
  local test on this: the local server has no CDN in front of it. After a deploy, check
  `curl -sI https://mekanika.org/_framework/<file>` for `last-modified` and
  `cf-cache-status` before calling it done.

---

## Standard Module Format

All calculation modules should follow the **Keyway (Key Connection) Module** format as the standard template. This ensures consistency across all modules.

### Module Structure Template

Based on `Pages/KeyConnection.razor` and `Services/KeyConnectionEngine.cs`:

#### 1. **Razor Component Structure** (`Pages/[ModuleName].razor`)

**REAL EXAMPLE: KeyConnection.razor** - Use this as your exact template!

```razor
@page "/key-connection"
@inject MaterialService MaterialService
@inject IJSRuntime JSRuntime

<PageTitle>Parallel Key Calculator - Mekanika</PageTitle>

<div class="page-header">
    <h1><span>🔑</span> Parallel Key Calculator</h1>
    <p>Parallel key connection design according to DIN 6885</p>
</div>

@if (!showResults)
{
    <!-- INPUT FORM -->
    <div class="form-grid">
        <!-- Shaft & Key Card -->
        <div class="card">
            <div class="card-header">
                <span>📏</span>
                <h2>Shaft & Key Dimensions</h2>
            </div>

            <div class="form-group">
                <label>Shaft Diameter (d)</label>
                <div class="input-group">
                    <input type="number" step="0.1" @bind="engine.ShaftDiameter" @bind:after="OnShaftDiameterChanged" placeholder="e.g. 40" />
                    <span class="unit">mm</span>
                </div>
            </div>

            @if (recommendedKey != null)
            {
                <div class="alert alert-success" style="margin: 12px 0;">
                    <span>💡</span>
                    <div>
                        <strong>Recommended:</strong> Key @recommendedKey.Width×@recommendedKey.Height mm
                        <button class="btn btn-primary" style="margin-left: 12px; padding: 4px 12px; font-size: 12px;" @onclick="ApplyRecommendedKey">Apply</button>
                    </div>
                </div>
            }

            <div class="form-group">
                <label>Key Width (b)</label>
                <div class="input-group">
                    <input type="number" step="0.1" @bind="engine.KeyWidth" />
                    <span class="unit">mm</span>
                </div>
            </div>

            <div class="form-group">
                <label>Key Height (h)</label>
                <div class="input-group">
                    <input type="number" step="0.1" @bind="engine.KeyHeight" />
                    <span class="unit">mm</span>
                </div>
            </div>

            <div class="form-group">
                <label>Key Length - Total (l)</label>
                <div class="input-group">
                    <input type="number" step="1" @bind="engine.KeyLength" placeholder="e.g. 50" />
                    <span class="unit">mm</span>
                </div>
                <small class="field-note">Effective length = l - b</small>
            </div>
        </div>

        <!-- Keyway Depths Card -->
        <div class="card">
            <div class="card-header">
                <span>📐</span>
                <h2>Keyway Depths</h2>
            </div>

            <div class="form-group">
                <label>Keyway Depth in Shaft (t₁)</label>
                <div class="input-group">
                    <input type="number" step="0.1" @bind="engine.KeywayDepthShaft" />
                    <span class="unit">mm</span>
                </div>
            </div>

            <div class="form-group">
                <label>Keyway Depth in Hub (t₂)</label>
                <div class="input-group">
                    <input type="number" step="0.1" @bind="engine.KeywayDepthHub" />
                    <span class="unit">mm</span>
                </div>
            </div>

            <div class="form-group">
                <label>Number of Keys</label>
                <select @bind="engine.NumberOfKeys">
                    <option value="1">1 Key</option>
                    <option value="2">2 Keys (180°)</option>
                    <option value="3">3 Keys (120°)</option>
                </select>
            </div>
        </div>

        <!-- Loading Card -->
        <div class="card">
            <div class="card-header">
                <span>⚡</span>
                <h2>Loading</h2>
            </div>

            <div class="form-group">
                <label>Applied Torque (T)</label>
                <div class="input-group">
                    <input type="number" step="1" @bind="engine.AppliedTorque" placeholder="e.g. 500" />
                    <span class="unit">Nm</span>
                </div>
            </div>

            <div class="form-group">
                <label>Load Factor (φ)</label>
                <select @bind="selectedLoadFactor" @bind:after="OnLoadFactorChanged">
                    <option value="1.0">1.0 - Static</option>
                    <option value="1.25">1.25 - Moderate shock</option>
                    <option value="1.5">1.5 - Heavy shock</option>
                    <option value="1.75">1.75 - Alternating</option>
                    <option value="2.0">2.0 - Impact</option>
                </select>
            </div>
        </div>

        <!-- Materials Card -->
        <div class="card">
            <div class="card-header">
                <span>🧱</span>
                <h2>Materials</h2>
            </div>

            <div class="form-group">
                <label>Shaft Material</label>
                <select @bind="selectedShaftMaterialIndex">
                    @for (int i = 0; i < materials.Count; i++)
                    {
                        <option value="@i">@materials[i].Name</option>
                    }
                </select>
            </div>

            <div class="form-group">
                <label>Hub Material</label>
                <select @bind="selectedHubMaterialIndex">
                    @for (int i = 0; i < materials.Count; i++)
                    {
                        <option value="@i">@materials[i].Name</option>
                    }
                </select>
            </div>

            <div class="form-group">
                <label>Key Material</label>
                <select @bind="selectedKeyMaterialIndex">
                    @for (int i = 0; i < materials.Count; i++)
                    {
                        <option value="@i">@materials[i].Name</option>
                    }
                </select>
            </div>
        </div>
    </div>

    <div class="button-group">
        <button class="btn btn-success btn-lg" @onclick="Calculate">
            <span>▶</span> Calculate
        </button>
        <button class="btn btn-secondary" @onclick="ClearForm">
            <span>🧹</span> Clear
        </button>
    </div>
}
else
{
    <!-- RESULTS -->
    <div class="button-group" style="margin-bottom: 24px;">
        <button class="btn btn-primary" @onclick="BackToInput">
            <span>←</span> Back to Input
        </button>
        <button class="btn btn-secondary" @onclick="ClearForm">
            <span>🆕</span> New Calculation
        </button>
        <button class="btn btn-info" @onclick="SaveAsPdf">
            <span>📄</span> Save as PDF
        </button>
    </div>

    <!-- Detailed Results Container -->
    <div id="results-content">
        <!-- Geometric Properties -->
        <div class="card">
            <div class="card-header"><span>📏</span><h2>Geometric & Physical Properties</h2></div>
            <table class="results-table">
                <thead><tr><th>Description</th><th>Symbol</th><th>Value</th><th>Unit</th></tr></thead>
                <tbody>
                    <tr><td>Shaft Diameter</td><td>d</td><td>@engine.ShaftDiameter.ToString("F1")</td><td>mm</td></tr>
                    <tr><td>Key Width</td><td>b</td><td>@engine.KeyWidth.ToString("F1")</td><td>mm</td></tr>
                    <tr><td>Key Height</td><td>h</td><td>@engine.KeyHeight.ToString("F1")</td><td>mm</td></tr>
                    <tr><td>Total Key Length</td><td>l</td><td>@engine.KeyLength.ToString("F1")</td><td>mm</td></tr>
                    <tr class="highlight"><td>Effective Key Length</td><td>l<sub>eff</sub></td><td>@engine.EffectiveLength.ToString("F1")</td><td>mm</td></tr>
                    <tr><td>Keyway Depth (Shaft)</td><td>t₁</td><td>@engine.KeywayDepthShaft.ToString("F2")</td><td>mm</td></tr>
                    <tr><td>Keyway Depth (Hub)</td><td>t₂</td><td>@engine.KeywayDepthHub.ToString("F2")</td><td>mm</td></tr>
                    <tr><td>Contact Area (Shaft)</td><td>A<sub>shaft</sub></td><td>@engine.ContactAreaShaft.ToString("F1")</td><td>mm²</td></tr>
                    <tr><td>Contact Area (Hub)</td><td>A<sub>hub</sub></td><td>@engine.ContactAreaHub.ToString("F1")</td><td>mm²</td></tr>
                    <tr><td>Number of Keys</td><td>n</td><td>@engine.NumberOfKeys</td><td>-</td></tr>
                </tbody>
            </table>
        </div>

        <!-- Forces -->
        <div class="card">
            <div class="card-header"><span>⚡</span><h2>Forces & Moments</h2></div>
            <table class="results-table">
                <thead><tr><th>Description</th><th>Symbol</th><th>Value</th><th>Unit</th></tr></thead>
                <tbody>
                    <tr><td>Applied Torque</td><td>T</td><td>@engine.AppliedTorque.ToString("F0")</td><td>Nm</td></tr>
                    <tr><td>Load Factor</td><td>φ</td><td>@engine.LoadFactor.ToString("F2")</td><td>-</td></tr>
                    <tr class="highlight"><td>Tangential Force (Total)</td><td>F<sub>t</sub></td><td>@engine.TangentialForce.ToString("F0")</td><td>N</td></tr>
                    <tr><td>Force per Key</td><td>F<sub>key</sub></td><td>@engine.ForcePerKey.ToString("F0")</td><td>N</td></tr>
                </tbody>
            </table>
        </div>

        <!-- Stresses -->
        <div class="card">
            <div class="card-header"><span>💪</span><h2>Stresses</h2></div>
            <table class="results-table">
                <thead><tr><th>Description</th><th>Symbol</th><th>Value</th><th>Unit</th></tr></thead>
                <tbody>
                    <tr><td>Surface Pressure (Shaft)</td><td>p<sub>shaft</sub></td><td>@engine.SurfacePressureShaft.ToString("F1")</td><td>MPa</td></tr>
                    <tr><td>Surface Pressure (Hub)</td><td>p<sub>hub</sub></td><td>@engine.SurfacePressureHub.ToString("F1")</td><td>MPa</td></tr>
                    <tr><td>Key Shear Stress</td><td>τ<sub>key</sub></td><td>@engine.ShearStress.ToString("F1")</td><td>MPa</td></tr>
                </tbody>
            </table>
        </div>

        <!-- Safety Factors -->
        <div class="card">
            <div class="card-header"><span>🛡️</span><h2>Safety Factors</h2></div>
            <table class="results-table">
                <thead><tr><th>Description</th><th>Symbol</th><th>Value</th><th>Status</th></tr></thead>
                <tbody>
                    <tr class="@GetSafetyRowClass(engine.SafetyFactorShaft)"><td>Safety Factor (Shaft)</td><td>SF<sub>shaft</sub></td><td>@engine.SafetyFactorShaft.ToString("F2")</td><td>@GetSafetyStatus(engine.SafetyFactorShaft)</td></tr>
                    <tr class="@GetSafetyRowClass(engine.SafetyFactorHub)"><td>Safety Factor (Hub)</td><td>SF<sub>hub</sub></td><td>@engine.SafetyFactorHub.ToString("F2")</td><td>@GetSafetyStatus(engine.SafetyFactorHub)</td></tr>
                    <tr class="@GetSafetyRowClass(engine.SafetyFactorShear)"><td>Safety Factor (Shear)</td><td>SF<sub>shear</sub></td><td>@engine.SafetyFactorShear.ToString("F2")</td><td>@GetSafetyStatus(engine.SafetyFactorShear)</td></tr>
                </tbody>
            </table>
        </div>

        <!-- Design Recommendation -->
        <div class="card">
            <div class="card-header"><span>📐</span><h2>Design Recommendation</h2></div>
            <table class="results-table">
                <thead><tr><th>Description</th><th>Symbol</th><th>Value</th><th>Unit</th></tr></thead>
                <tbody>
                    <tr class="highlight"><td>Required Key Length (min)</td><td>l<sub>req</sub></td><td>@engine.RequiredKeyLength.ToString("F0")</td><td>mm</td></tr>
                    <tr><td>Provided Key Length</td><td>l</td><td>@engine.KeyLength.ToString("F0")</td><td>mm</td></tr>
                    <tr><td>Length Margin</td><td>Δl</td><td>@((engine.KeyLength - engine.RequiredKeyLength).ToString("F0"))</td><td>mm</td></tr>
                </tbody>
            </table>

            @if (engine.KeyLength < engine.RequiredKeyLength)
            {
                <div class="alert alert-danger" style="margin-top: 16px;">⚠️ <strong>Warning:</strong> Key length is insufficient! Increase to at least @engine.RequiredKeyLength.ToString("F0") mm.</div>
            }
            else if (engine.SafetyFactorMin < 1.0)
            {
                <div class="alert alert-danger" style="margin-top: 16px;">⚠️ <strong>Warning:</strong> Safety factor below 1.0! Design is unsafe.</div>
            }
            else if (engine.SafetyFactorMin < 1.5)
            {
                <div class="alert alert-warning" style="margin-top: 16px;">⚡ <strong>Note:</strong> Safety factor is marginal. Consider increasing key length.</div>
            }
            else
            {
                <div class="alert alert-success" style="margin-top: 16px;">✓ <strong>OK:</strong> Design meets safety requirements.</div>
            }
        </div>
    </div>
}

<style>
    /* Results Tables - CRITICAL: Copy all these styles exactly */
    .results-table {
        width: 100%;
        border-collapse: collapse;
        font-size: 14px;
    }

    .results-table th {
        background: #f8f9fa;
        padding: 12px 16px;
        text-align: left;
        font-weight: 600;
        color: #2c3e50;
        border-bottom: 2px solid #dee2e6;
    }

    .results-table td {
        padding: 10px 16px;
        border-bottom: 1px solid #eee;
    }

    .results-table tr:hover {
        background: #f8f9fa;
    }

    /* Row state classes - CRITICAL for visual feedback */
    .results-table tr.highlight {
        background: #e3f2fd;
        font-weight: 500;
    }

    .results-table tr.warning {
        background: #fff8e1;
    }

    .results-table tr.danger {
        background: #ffebee;
    }

    .results-table tr.success {
        background: #e8f5e9;
    }

    /* Column widths - CRITICAL for proper layout */
    .results-table th:nth-child(1) { width: 40%; }
    .results-table th:nth-child(2) { width: 15%; text-align: center; }
    .results-table th:nth-child(3) { width: 25%; text-align: right; }
    .results-table th:nth-child(4) { width: 20%; text-align: center; }

    /* Column alignment and styling */
    .results-table td:nth-child(2) {
        text-align: center;
        font-family: 'Times New Roman', serif;
        font-style: italic;
        color: #666;
    }

    .results-table td:nth-child(3) {
        text-align: right;
        font-weight: 500;
        font-family: 'Consolas', monospace;
    }

    .results-table td:nth-child(4) {
        text-align: center;
        color: #666;
    }
</style>

@code {
    private KeyConnectionEngine engine = new();
    private List<Material> materials = new();
    private bool showResults = false;
    private KeyDimension? recommendedKey = null;
    private string selectedLoadFactor = "1.0";
    private int selectedShaftMaterialIndex = 2;
    private int selectedHubMaterialIndex = 2;
    private int selectedKeyMaterialIndex = 2;

    protected override void OnInitialized()
    {
        materials = MaterialService.GetMaterials();
        engine.LoadFactor = 1.0;
        engine.NumberOfKeys = 1;
    }

    private void OnShaftDiameterChanged() => recommendedKey = KeyConnectionEngine.GetStandardKey(engine.ShaftDiameter);

    private void OnLoadFactorChanged()
    {
        if (double.TryParse(selectedLoadFactor, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double factor))
            engine.LoadFactor = factor;
    }

    private void ApplyRecommendedKey()
    {
        if (recommendedKey != null)
        {
            engine.KeyWidth = recommendedKey.Width;
            engine.KeyHeight = recommendedKey.Height;
            engine.KeywayDepthShaft = recommendedKey.DepthShaft;
            engine.KeywayDepthHub = recommendedKey.DepthHub;
        }
    }

    private string GetSafetyRowClass(double sf) => sf < 1.0 ? "danger" : sf < 1.5 ? "warning" : "success";
    private string GetSafetyStatus(double sf) => sf < 1.0 ? "❌ FAIL" : sf < 1.5 ? "⚠️ Marginal" : "✓ OK";

    private void Calculate()
    {
        if (engine.ShaftDiameter <= 0 || engine.KeyWidth <= 0 || engine.KeyHeight <= 0 || engine.KeyLength <= 0 || engine.AppliedTorque <= 0) return;
        engine.ShaftMaterial = materials[selectedShaftMaterialIndex];
        engine.HubMaterial = materials[selectedHubMaterialIndex];
        engine.KeyMaterial = materials[selectedKeyMaterialIndex];
        engine.Calculate();
        showResults = true;
    }

    private void BackToInput() => showResults = false;

    private void ClearForm()
    {
        engine = new KeyConnectionEngine { LoadFactor = 1.0, NumberOfKeys = 1 };
        recommendedKey = null;
        selectedLoadFactor = "1.0";
        showResults = false;
    }

    private async Task SaveAsPdf()
    {
        try
        {
            await JSRuntime.InvokeVoidAsync("generatePdf", "results-content", $"KeyConnection-Report-{DateTime.Now:yyyyMMdd_HHmmss}.pdf");
        }
        catch (Exception ex)
        {
            await JSRuntime.InvokeVoidAsync("console.error", $"PDF generation error: {ex.Message}");
        }
    }
}
```

#### 2. **Calculation Engine Structure** (`Services/[ModuleName]Engine.cs`)

**REAL EXAMPLE: KeyConnectionEngine.cs** - Use this as your exact template!

```csharp
using MechanicalCalculatorWeb.Models;

namespace MechanicalCalculatorWeb.Services;

/// <summary>
/// Parallel key connection calculation engine based on DIN 6885
/// </summary>
public class KeyConnectionEngine
{
    // ============ INPUT PARAMETERS ============

    // Input Parameters - Shaft
    public double ShaftDiameter { get; set; }         // mm

    // Input Parameters - Key Dimensions
    public double KeyWidth { get; set; }              // b (mm)
    public double KeyHeight { get; set; }             // h (mm)
    public double KeyLength { get; set; }             // l (mm)
    public double KeywayDepthShaft { get; set; }      // t1 (mm)
    public double KeywayDepthHub { get; set; }        // t2 (mm)
    public int NumberOfKeys { get; set; } = 1;

    // Input Parameters - Loading
    public double AppliedTorque { get; set; }         // Nm
    public double LoadFactor { get; set; } = 1.0;     // Application factor

    // Materials
    public Material ShaftMaterial { get; set; } = new();
    public Material HubMaterial { get; set; } = new();
    public Material KeyMaterial { get; set; } = new();

    // ============ CALCULATED VALUES ============

    // Calculated Values - Geometry
    public double EffectiveLength { get; set; }       // mm (l - b for round end keys)
    public double ContactAreaShaft { get; set; }      // mm²
    public double ContactAreaHub { get; set; }        // mm²
    public double ShearArea { get; set; }             // mm²

    // Calculated Values - Forces
    public double TangentialForce { get; set; }       // N
    public double ForcePerKey { get; set; }           // N

    // Calculated Values - Stresses
    public double SurfacePressureShaft { get; set; }  // MPa
    public double SurfacePressureHub { get; set; }    // MPa
    public double ShearStress { get; set; }           // MPa

    // Allowable Values
    public double AllowablePressureShaft { get; set; } // MPa
    public double AllowablePressureHub { get; set; }   // MPa
    public double AllowableShear { get; set; }         // MPa

    // Safety Factors
    public double SafetyFactorShaft { get; set; }
    public double SafetyFactorHub { get; set; }
    public double SafetyFactorShear { get; set; }
    public double SafetyFactorMin { get; set; }

    // Required Length
    public double RequiredKeyLength { get; set; }     // mm

    // ============ STANDARD DATA (DIN 6885) ============

    // Standard key dimensions from DIN 6885
    public static readonly List<KeyDimension> StandardKeys = new()
    {
        new KeyDimension { ShaftDiaMin = 6, ShaftDiaMax = 8, Width = 2, Height = 2, DepthShaft = 1.2, DepthHub = 1.0 },
        new KeyDimension { ShaftDiaMin = 8, ShaftDiaMax = 10, Width = 3, Height = 3, DepthShaft = 1.8, DepthHub = 1.4 },
        new KeyDimension { ShaftDiaMin = 10, ShaftDiaMax = 12, Width = 4, Height = 4, DepthShaft = 2.5, DepthHub = 1.8 },
        new KeyDimension { ShaftDiaMin = 12, ShaftDiaMax = 17, Width = 5, Height = 5, DepthShaft = 3.0, DepthHub = 2.3 },
        new KeyDimension { ShaftDiaMin = 17, ShaftDiaMax = 22, Width = 6, Height = 6, DepthShaft = 3.5, DepthHub = 2.8 },
        new KeyDimension { ShaftDiaMin = 22, ShaftDiaMax = 30, Width = 8, Height = 7, DepthShaft = 4.0, DepthHub = 3.3 },
        new KeyDimension { ShaftDiaMin = 30, ShaftDiaMax = 38, Width = 10, Height = 8, DepthShaft = 5.0, DepthHub = 3.3 },
        new KeyDimension { ShaftDiaMin = 38, ShaftDiaMax = 44, Width = 12, Height = 8, DepthShaft = 5.0, DepthHub = 3.3 },
        new KeyDimension { ShaftDiaMin = 44, ShaftDiaMax = 50, Width = 14, Height = 9, DepthShaft = 5.5, DepthHub = 3.8 },
        new KeyDimension { ShaftDiaMin = 50, ShaftDiaMax = 58, Width = 16, Height = 10, DepthShaft = 6.0, DepthHub = 4.3 },
        new KeyDimension { ShaftDiaMin = 58, ShaftDiaMax = 65, Width = 18, Height = 11, DepthShaft = 7.0, DepthHub = 4.4 },
        new KeyDimension { ShaftDiaMin = 65, ShaftDiaMax = 75, Width = 20, Height = 12, DepthShaft = 7.5, DepthHub = 4.9 },
        new KeyDimension { ShaftDiaMin = 75, ShaftDiaMax = 85, Width = 22, Height = 14, DepthShaft = 9.0, DepthHub = 5.4 },
        new KeyDimension { ShaftDiaMin = 85, ShaftDiaMax = 95, Width = 25, Height = 14, DepthShaft = 9.0, DepthHub = 5.4 },
        new KeyDimension { ShaftDiaMin = 95, ShaftDiaMax = 110, Width = 28, Height = 16, DepthShaft = 10.0, DepthHub = 6.4 },
        new KeyDimension { ShaftDiaMin = 110, ShaftDiaMax = 130, Width = 32, Height = 18, DepthShaft = 11.0, DepthHub = 7.4 }
    };

    public static KeyDimension? GetStandardKey(double shaftDiameter)
    {
        return StandardKeys.FirstOrDefault(k =>
            shaftDiameter > k.ShaftDiaMin && shaftDiameter <= k.ShaftDiaMax);
    }

    // ============ MAIN CALCULATION METHOD ============

    public void Calculate()
    {
        CalculateGeometry();
        CalculateForces();
        CalculateStresses();
        CalculateAllowableValues();
        CalculateSafetyFactors();
        CalculateRequiredLength();
    }

    // ============ CALCULATION STEPS ============

    private void CalculateGeometry()
    {
        // Effective length (assuming round-end key)
        EffectiveLength = KeyLength - KeyWidth;
        if (EffectiveLength < 0) EffectiveLength = KeyLength * 0.9;

        // Contact areas (DIN 6885)
        // Shaft contact: effective length × keyway depth in shaft (t1)
        ContactAreaShaft = EffectiveLength * KeywayDepthShaft;

        // Hub contact: effective length × keyway depth in hub (t2)
        ContactAreaHub = EffectiveLength * KeywayDepthHub;

        // Shear area
        ShearArea = EffectiveLength * KeyWidth;
    }

    private void CalculateForces()
    {
        // Tangential force from torque: F = 2T / d
        double radius = ShaftDiameter / 2000.0; // m
        TangentialForce = (AppliedTorque * LoadFactor) / radius;

        // Force per key
        double keyFactor = NumberOfKeys > 1 ? 0.75 * NumberOfKeys : 1.0;
        ForcePerKey = TangentialForce / keyFactor;
    }

    private void CalculateStresses()
    {
        // Surface pressure on shaft side
        if (ContactAreaShaft > 0)
        {
            SurfacePressureShaft = ForcePerKey / ContactAreaShaft;
        }

        // Surface pressure on hub side
        if (ContactAreaHub > 0)
        {
            SurfacePressureHub = ForcePerKey / ContactAreaHub;
        }

        // Shear stress in key
        if (ShearArea > 0)
        {
            ShearStress = ForcePerKey / ShearArea;
        }
    }

    private void CalculateAllowableValues()
    {
        // Allowable surface pressure depends on loading type
        // For static/light shock: ~0.9 × Re
        // For heavy shock: ~0.6 × Re
        double pressureFactor = 0.9; // Assuming normal operation

        AllowablePressureShaft = ShaftMaterial.YieldStrength * pressureFactor;
        AllowablePressureHub = HubMaterial.YieldStrength * pressureFactor;

        // Allowable shear stress: ~0.6 × Re
        AllowableShear = KeyMaterial.YieldStrength * 0.6;
    }

    private void CalculateSafetyFactors()
    {
        // Safety factors
        SafetyFactorShaft = SurfacePressureShaft > 0
            ? AllowablePressureShaft / SurfacePressureShaft : 999;

        SafetyFactorHub = SurfacePressureHub > 0
            ? AllowablePressureHub / SurfacePressureHub : 999;

        SafetyFactorShear = ShearStress > 0
            ? AllowableShear / ShearStress : 999;

        // Minimum safety factor
        SafetyFactorMin = Math.Min(Math.Min(SafetyFactorShaft, SafetyFactorHub), SafetyFactorShear);
    }

    private void CalculateRequiredLength()
    {
        // Calculate minimum required key length based on surface pressure
        double heightShaft = KeyHeight - KeywayDepthShaft;
        double requiredFromShaft = (ForcePerKey / AllowablePressureShaft) / heightShaft;
        double requiredFromHub = (ForcePerKey / AllowablePressureHub) / KeywayDepthHub;
        double requiredFromShear = (ForcePerKey / AllowableShear) / KeyWidth;

        double maxRequired = Math.Max(Math.Max(requiredFromShaft, requiredFromHub), requiredFromShear);

        // Add key width for round-end key
        RequiredKeyLength = maxRequired + KeyWidth;

        // Round up to nearest 5mm
        RequiredKeyLength = Math.Ceiling(RequiredKeyLength / 5.0) * 5.0;
    }
}

// ============ SUPPORTING CLASSES ============

public class KeyDimension
{
    public double ShaftDiaMin { get; set; }
    public double ShaftDiaMax { get; set; }
    public double Width { get; set; }      // b
    public double Height { get; set; }     // h
    public double DepthShaft { get; set; } // t1
    public double DepthHub { get; set; }   // t2

    public override string ToString() => $"{Width}×{Height} (b×h)";
}
```

---

## Key Design Principles

### 1. **Two-Phase Interface**
- **Input Phase**: User enters all parameters in organized cards
- **Results Phase**: Comprehensive results presented in detailed tables
- Clear navigation between phases with "Back to Input", "New Calculation", and "Save as PDF" buttons

### 2. **Results Organization**
Results are presented in categorized tables:

- **Geometric & Physical Properties**
- **Forces & Moments**
- **Stresses**
- **Safety Factors**
- **Design Recommendations**

Each category is displayed in a standardized 4-column table format with proper highlighting for important values.

### 3. **Visual Feedback System**

**Table Row Classes:**
- `.highlight` - Important calculated values (light blue background)
- `.warning` - Marginal/concerning values (yellow background)
- `.danger` - Failed/critical values (red background)
- `.success` - Passed/safe values (green background)

**Safety Factor Color Coding:**
- `SF < 1.0` → Red (Danger) → "❌ FAIL"
- `1.0 ≤ SF < 1.5` → Yellow (Warning) → "⚠️ Marginal"
- `SF ≥ 1.5` → Green (Success) → "✓ OK"

**Alert Messages:**
- Danger alerts for design failures
- Warning alerts for marginal designs
- Success alerts for adequate designs

### 4. **Table Structure**
All results tables follow this format:
- **Column 1 (40%)**: Description in plain language
- **Column 2 (15%)**: Mathematical symbol (italic, centered)
- **Column 3 (25%)**: Numerical value (right-aligned, monospace font)
- **Column 4 (20%)**: Unit or status (centered)

### 5. **Calculation Engine Pattern**
```
Input Validation → Calculate() → {
    CalculateGeometry()
    CalculateForces()
    CalculateStresses()
    CalculateAllowableValues()
    CalculateSafetyFactors()
    CalculateRequiredDimensions()
}
```

### 6. **PDF Export**
- Simplified HTML/CSS for PDF generation
- Consistent branding (footer with Mekanika.org)
- Timestamp and standard reference
- All relevant results included

---

## Naming Conventions

### Files
- Razor pages: `PascalCase.razor` (e.g., `KeyConnection.razor`)
- Services: `PascalCaseEngine.cs` (e.g., `KeyConnectionEngine.cs`)
- Models: `PascalCase.cs` (e.g., `Material.cs`)

### CSS Classes
- Component classes: `kebab-case` (e.g., `.result-card`, `.form-grid`)
- State classes: `lowercase` (e.g., `.highlight`, `.warning`, `.danger`)

### Variables
- C# properties: `PascalCase` (e.g., `ShaftDiameter`)
- C# local variables: `camelCase` (e.g., `selectedMaterialIndex`)
- HTML attributes: `kebab-case` (e.g., `@bind:after`)

---

## Icons Used
Standard emoji icons for consistency:
- 📏 Geometry/Dimensions
- ⚡ Forces/Loading
- 💪 Stresses
- 🛡️ Safety Factors
- 📐 Design/Recommendations
- 🧱 Materials
- 🔬 Surface Properties
- 📚 Education/Theory
- 📄 PDF Export
- 🆕 New/Clear
- ▶ Calculate/Start
- ← Back
- ✓ Success/OK
- ⚠️ Warning
- ❌ Fail/Error

---

## Current Modules Status

### Calculation Modules

| Module | File | showResults | results-table | SaveAsPdf | GetSafetyRowClass | Status |
|--------|------|:-----------:|:-------------:|:---------:|:-----------------:|--------|
| **Key Connection** | KeyConnection.razor | ✅ | ✅ | ✅ | ✅ | ✅ **Full Standard** |
| **Interference Fit** | InterferenceFit.razor | ✅ | ✅ | ✅ | ✅ | ✅ **Full Standard** |
| **Taper Fit** | TaperFit.razor | ✅ | ✅ | ✅ | ✅ | ✅ **Full Standard** |
| **Single Bolt** | SingleBolt.razor | ✅ | ✅ | ✅ | ✅ | ✅ **Full Standard** |
| **Clamp Connection** | ClampConnection.razor | ✅ | ✅ | ✅ | ✅ | ✅ **Full Standard** |
| **Extension Spring** | ExtensionSpring.razor | ✅ | ✅ | ✅ | ✅ | ✅ **Full Standard** |
| **Torsion Spring** | TorsionSpring.razor | ✅ | ✅ | ✅ | ✅ | ✅ **Full Standard** |
| **Disc Spring** | DiscSpring.razor | ✅ | ✅ | ✅ | ✅ | ✅ **Full Standard** (bands 1.00/1.10, see below) |
| **Gear Pair** | GearPair.razor | ✅ | ✅ | ✅ | ✅ | ✅ **Full Standard** |
| **Internal Gear Pair** | InternalGearPair.razor → GearPair.razor | ✅ | ✅ | ✅ | ✅ | ✅ **Full Standard** (same component) |
| **Ball Bearing** | BallBearing.razor | ✅ | ✅ | ✅ | inline | ✅ rows coloured inline (S₀ 1,0 / 1,5) |
| **Roller Bearing** | RollerBearing.razor | ✅ | ✅ | ✅ | inline | ✅ rows coloured inline (S₀ 1,0 / 2,0 — roller practice) |
| **Compression Spring** | CompressionSpring.razor | ✅ | ✅ | ✅ | `GetBandClass` | ✅ bands 1,0 / 1,2 (1,1 at solid length) |
| **Moment of Inertia** | MomentOfInertia.razor | ✅ | ✅ | ✅ | n/a | ✅ a section-property calculator: no safety factor exists |
| **Limits and Fits** | LimitsFits.razor | ✅ | ✅ | ✅ | n/a | ✅ **Full Standard** (no safety factor exists: a lookup, see below) |
| **Tolerance Stack-Up** | ToleranceStackUp.razor | ✅ | ✅ | ✅ | n/a | ✅ **Full Standard** (a verdict on the requirement, not a safety factor; see below) |
| **O-Ring Groove** | ORing.razor | ✅ | ✅ | ✅ | by level | ✅ **Full Standard** (recommended ranges, not safety factors; see below) |
| **Stepped Shaft** | Shaft.razor | ✅ | ✅ | ✅ | `SafetyClass` | ✅ **Full Standard** (upper band is the user's target, default 1.5; see below) |
| **Spline** | Spline.razor | ✅ | ✅ | ✅ | by level | ✅ **Full Standard** (see below) |
| **Three-Gear Train** | GearTrain.razor | ✅ | ✅ | ✅ | by level | ✅ **Full Standard** (required 1,4 root, 1,0 flank; see below) |
| **Bolt Circle** | BoltCircle.razor | ✅ | ✅ | ✅ | by level | ✅ **Full Standard** (each check has its own requirement; see below) |
| **Planetary Gear** | PlanetaryGear.razor | ✅ | ✅ | ✅ | by level | ✅ **Full Standard** (required 1,4 root, 1,0 flank; see below) |
| **Column Buckling** | Buckling.razor | ✅ | ✅ | ✅ | by level | ✅ **Full Standard** (required safety is the user's, default 3; see below) |

### Info / Database Pages (Standard format not required)

| Page | File | Notes |
|------|------|-------|
| Home | Index.razor | Landing page |
| About | About.razor | Project info |
| Contact | Contact.razor | Contact form |
| Materials DB | Materials.razor | Material database |
| Bearings DB | Bearings.razor | Bearing database |
| Bolt DB | BoltDatabase.razor | Bolt database |

### Summary

- ✅ **Full Standard (18/22 calc modules):** Shaft, Spline, KeyConnection, InterferenceFit, TaperFit, SingleBolt, ClampConnection, ExtensionSpring, TorsionSpring, DiscSpring, GearPair, GearTrain, PlanetaryGear, BoltCircle, Buckling, LimitsFits, ToleranceStackUp, ORing
- **The other four (Dec 2026, re-read rather than carried forward):** BallBearing, RollerBearing and CompressionSpring colour their safety rows inline, each with thresholds chosen for that check (a roller bearing's S₀ wants 2,0, a spring's static check 1,2) — so a shared 1,0/1,5 helper would be a regression, not a tidy-up; if one is ever extracted it must take the thresholds explicitly, like DiscSpring's `GetBandClass`. MomentOfInertia computes section properties and has no safety factor at all, like LimitsFits. This list called all four "missing GetSafetyRowClass" for over a year.

**DiscSpring names its helpers `GetBandClass` / `GetBandStatus`, and that is deliberate.** They
take explicit thresholds (1.00 fail, 1.10 low) instead of the usual 1.0/1.5, because the DIN 2093
limits are permissible values already, and its own series A discs reach the static one just at flat —
a second factor of 1.5 on top would call every ordinary disc "Marginal". The thresholds are printed under the table, the way the single bolt's
are. A module whose permissible value already contains the margin should do the same.

---

## Next Steps

When updating other modules to match the keyway format:

1. **Update Results Section Structure:**
   - Organize detailed results into categorized cards
   - Use standardized table structure with 4 columns
   - Apply consistent row highlighting (`.highlight`, `.warning`, `.danger`, `.success`)
   - Remove any old summary cards (results-header)

2. **Add Safety Factor Sections:**
   - Create dedicated safety factors table
   - Show individual safety factors for each failure mode
   - Use color-coded status (❌ FAIL, ⚠️ Marginal, ✓ OK)

3. **Add Design Recommendation Card (if applicable):**
   - Show required vs. provided dimensions
   - Calculate margins
   - Display context-aware alerts (danger/warning/success)

4. **Update Styling:**
   - Copy all style definitions from KeyConnection.razor
   - Include results-table styles with proper column widths
   - Ensure responsive design for mobile

5. **Add PDF Export:**
   - Add IJSRuntime injection
   - Create `SaveAsPdf()` method
   - Implement `GeneratePdfHtml()` with all critical results
   - Add "Save as PDF" button to results section

6. **Add Helper Methods:**
   - `GetSafetyRowClass(double sf)` for row coloring
   - `GetSafetyStatus(double sf)` for status text

---

## Developer Notes

- All calculations should include proper input validation
- Use meaningful variable names that match engineering terminology
- Comment complex calculations with formulas
- Always provide units in the UI
- Material properties are injected via `MaterialService`
- PDF generation uses JavaScript interop with jsPDF library (`Pages/pdfGenerator.js`)
- **Every calculator shows why Calculate refused.** All twenty-two (twenty-three routes — internal-gear
  shares gear-pair's component) fill a `List<string>` and
  render `Shared/ValidationAlert.razor` above the button (moment-of-inertia uses its own
  `validationError` string). A bare `return` in a Calculate guard is a bug: the button
  appears dead and the visitor cannot tell the app from a broken page. gear-pair was the
  last one still doing it and was fixed in Aug 2026.
- **A refused Calculate must also leave the results view** (`showResults = false`). Calculate
  is normally only reachable from the form, but `ApplyShareState` calls it too, and a shared
  link opened while results are on screen is a fragment-only navigation: the page is not
  rebuilt. If the new link fails validation, the PREVIOUS link's results stay up under the
  new "Opened from a shared link" banner. Found and fixed on limits-fits (Nov 2026), and
  **closed across all fourteen in Nov 2026** — 15 refusal points, because ball-bearing has
  three and moment-of-inertia guards on `!engine.ValidateInputs()` rather than on a message
  list. Every one carries the same comment. The "Opened from a shared link" banner renders
  *inside* the results branch on every page, so resetting `showResults` takes it off screen
  too and no separate flag is needed; adding a new calculator means adding the line.

### **Result-table column rules are duplicated in twenty-one pages — keep them identical**

Every single-shape calculator declares the same `.results-table` column widths and
alignments in its own Razor `<style>` block. `tools/check-table-css.mjs` (run by the deploy
workflow) fails the build if they stop matching. The canonical block is 40/15/25/20 with
`'Consolas', 'Courier New', monospace` for the value column.

They had drifted: eight pages used 40/15/25/20 and three (key-connection, clamp-connection,
moment-of-inertia) used 45/15/25/15. Nothing surfaces that — each page looks fine alone and
they only disagree side by side, which is how it was eventually caught (Aug 2026).

**gear-pair is excluded from the check, deliberately.** It is the only page with more than
one table shape — 12 tables of Description | Symbol | Gear 1 | Gear 2 | Unit, 8 of
Description | Symbol | Value | Unit, and 2 of six columns — and a single 5-column rule set
was being applied to all of them. In the 4-column tables that styled the Unit column as if
it were "Gear 2": right-aligned monospace instead of centred grey, with the declared widths
summing to 83%. Its rules are now selected by `:nth-child(n):nth-last-child(m)`, which
matches a cell only in a row of exactly n+m-1 cells, so each shape gets its own set and a
new column is picked up automatically.

**Two 6-column tables there are structurally identical and semantically are not** —
`Description | Symbol | Gear 1 | Gear 2 | Required | Status` versus the micropitting sweep
`Point | gY | ρn,Y | X_Y | Θfl,Y | λGF,Y`, a label followed by five numbers. No selector can
tell them apart, so the second carries an explicit `.results-table-numeric`.

**Why the twelve duplicates have not simply been merged into `modern-icons.css`:** two pages
use `.results-table` for something else — `MyCalculations` for the saved-calculations list and
`Account` for a two-column key/value table — and a shared rule would restyle both. Scoping it
with the obvious `#results-content` prefix then out-specifies gear-pair's rules, because an id
beats any number of pseudo-classes, and would silently re-lay-out its 5-column tables. Merging
means untangling that first; until then, one canonical copy and a build check.

### **Numbers are formatted in the invariant culture, app-wide**

`Program.cs` pins `CultureInfo.DefaultThreadCurrentCulture`/`CurrentCulture` (and the UI
pair) to `InvariantCulture` before the host is built, so the result tables read the same
for every visitor. The UI is English throughout; the numbers match it.

**The input boxes are not covered by this and cannot be.** The 204
`<input type="number">` fields hold an invariant value in the DOM — the HTML spec fixes
that — but the browser *draws* them in the operating system's locale. Under a Turkish
system locale Chromium renders `value="40.5"` as **`40,5`**. A `lang="en"` attribute on the
document or on the field itself was tested and changes nothing. So on a non-English machine
the entry field shows `40,5` while the results show `40.5`.

That mismatch is known, was chosen deliberately (Aug 2026) over the alternative of letting
the results follow the browser too, and is the one thing to remember before "fixing" the
number formatting again:

- **Before the pin the two sides agreed** — both followed the browser, both showed `40,5`
  on a Turkish machine. The pin did not remove an inconsistency, it introduced one on
  non-English machines in exchange for a stable results format. Reverting it is a real
  option; it is a presentation choice, not a correctness one.
- **Never move the fields to `type="text"` to force a dot.** Blazor would parse them with
  the invariant culture, and a visitor typing `40,5` — which the number field accepts today
  and converts correctly — would have the value silently read as nothing. A cosmetic
  mismatch is cheaper than losing an input.
- **Nothing that round-trips depends on the pin.** `CalculationState` writes and reads every
  number with an explicit `InvariantCulture`, so share links and cloud-saved calculations are
  unaffected either way.

**Lookup keys are lowercased with `ToLowerInvariant`, never `ToLower`** — and this is
independent of the pin, which is why it is a separate rule. Turkish lowercases `I` to
dotless `ı`, so under a Turkish culture `"Cast Iron"` became `"cast ıron"`, matched no arm
of `BoltCalculationEngine`'s material fallback, and silently returned the 235 MPa
mild-steel default in place of 300. The same applies to its surface-finish and location
switches, to the `Contains("alumin")` thread-engagement tests in `BoltCalculationEngine`
and `SingleBolt.razor`, and to `BoltService.GetHoleClearance`. A key that a human reads as
a fixed string must not change meaning with the visitor's language.

---

## Important Notes for Implementation

### When Creating New Modules:

1. **Copy the EXACT structure** from KeyConnection.razor and KeyConnectionEngine.cs
2. **Preserve the table structure** - 4 columns with correct widths
3. **Use the exact CSS classes** - .results-table, .highlight, .warning, .danger, .success
4. **Follow the calculation flow** - Geometry → Forces → Stresses → Allowables → Safety Factors → Requirements
5. **Keep the helper methods** - GetSafetyRowClass() and GetSafetyStatus()
6. **Maintain the alert logic** - Three-level alerts (danger/warning/success)
7. **Include PDF functionality** - SaveAsPdf() calling generatePdf with "results-content" div

### Key Differences from Old Template:

- ✅ **Detailed results tables** instead of summary cards
- ✅ **Four distinct result categories** (Geometry, Forces, Stresses, Safety Factors)
- ✅ **Color-coded safety factor rows** with status text
- ✅ **Design recommendation card** with margin calculations
- ✅ **Context-aware alerts** based on actual design status
- ✅ **Simplified PDF export** (no HTML generation in code)

---

---

## 🚀 Growth & Marketing Strategy

### **Current Analytics (as of Feb 2025)**
```
Monthly Statistics:
- Active Users: 54
- Total Events: 374
- Avg Session: 42 seconds
- Traffic: ~70% organic (Google)
- Geographic: Global (Ankara, Berlin, NYC, Anyang-si, etc.)

Top Modules (by usage):
1. Interference Fit Calculator (8 uses)
2. Taper Fit Calculator (11 uses)
3. Single Bolt Calculator (16 uses)

Growth Target (3 months):
- Conservative: 500 users/month (10x)
- Aggressive: 1,000 users/month (20x)
```

### **Contact & Communication**
```
Email Structure:
- contact@mekanika.org (Primary - General inquiries)
- info@mekanika.org (Alternative)
- support@mekanika.org (User support)
- youtube@mekanika.org (YouTube channel management)
- noreply@mekanika.org (Automated emails)

Future:
- api@mekanika.org (API inquiries)
- business@mekanika.org (B2B partnerships)

Provider: Zoho Mail (Free tier) → Migrate to Google Workspace when scaling
```

### **YouTube Content Strategy**

**Channel Information:**
- Channel Name: Mekanika
- Email: youtube@mekanika.org
- Target: Engineering professionals & students
- Language: English (primary), Turkish (future)

**Video Content Plan:**

**A. Channel Trailer (2-3 min) - General Introduction**
```
Script Structure:
[0:00-0:15] Hook: "Engineering calculations in seconds, not hours"
[0:15-0:45] Problem statement: Manual calculations are slow and error-prone
[0:45-1:30] Solution demo: Quick showcase of calculators
[1:30-2:00] Key features: 15+ calculators, standards-based, 100% free
[2:00-2:30] Call to action: Visit mekanika.org
[2:30-2:45] Subscribe prompt

Production: Screen recording + AI voiceover
```

**B. Module Tutorial Videos (5-7 min each)**
```
Standard Tutorial Template:
[0:00-0:20] Intro + Learning objectives
[0:20-1:00] Theory basics (relevant standard explanation)
[1:00-5:00] Step-by-step calculator demonstration (real example)
[5:00-6:00] Results interpretation & validation
[6:00-6:30] Tips & best practices
[6:30-7:00] Related calculators + CTA

Production Method:
- Screen recording with annotations
- AI-generated voiceover (natural, professional)
- Background music (royalty-free)
- Branded intro/outro (5 seconds)
```

**C. Video Priority Order (Phase 1 - First 5 videos)**
```
Based on current analytics and strategic importance:

1. "Interference Fit Calculator Tutorial - DIN 7190"
   - Most complex, high professional value
   - Keywords: press fit, shrink fit, shaft hub connection

2. "Single Bolt Connection Calculator - VDI 2230"
   - Most used module (16 uses)
   - High practical application

3. "Taper Fit Calculator - Complete Guide"
   - Second most used (11 uses)
   - Unique offering (fewer online alternatives)

4. "Ball Bearing Life Calculation - ISO 281"
   - Universal application
   - High search volume

5. "Parallel Key Connection - DIN 6885"
   - Standard format example
   - Good educational value

Phase 2 (Next 5-10 videos):
- Remaining calculators
- "Common Mistakes" series
- "Material Selection Guide"
- "Understanding Safety Factors"
```

**D. Video SEO Optimization**
```
Title Format:
"[Calculator Name] Tutorial - [Standard] | Free Online Tool"

Example:
"Interference Fit Calculator Tutorial - DIN 7190 | Free Engineering Tool"

Description Template:
---
Learn how to use the [Calculator Name] on Mekanika.org for professional engineering calculations.

🔗 Try it now: https://mekanika.org/[module-url]

⏱️ Timestamps:
0:00 Introduction
0:20 Theory & Standards
1:00 Calculator Demo
5:00 Results Interpretation
6:00 Tips & Best Practices

📚 Standards Covered:
- [DIN/ISO/EN Standard]
- Key equations explained
- Safety factor guidelines

🔧 Related Calculators:
- [Module 1]: https://mekanika.org/...
- [Module 2]: https://mekanika.org/...

📧 Contact: contact@mekanika.org
🌐 Website: https://mekanika.org

#MechanicalEngineering #EngineeringCalculator #[ModuleName] #DIN #ISO #FreeTools
---

Tags (15-20):
mechanical engineering, calculator, free tool, [module specific],
[standard name], engineering design, calculations, online tool,
shaft design, bearing selection, etc.

Thumbnail:
- Calculator screenshot (clean, high-res)
- Bold text: "[Calculator Name]"
- Subtitle: "Free Tutorial"
- Mekanika logo
- Bright colors (high CTR)
```

### **SEO & Analytics Implementation**

**A–B. Analytics: only after consent, and never with inputs (Dec 2026)**

The privacy page said inputs never leave the device while thirteen calculators sent diameters,
loads and safety factors to GA4 with `calculation_completed`, and validation messages (which quote
the inputs) with `calculation_error`. It had been so since `analytics.js` was repaired in Aug 2026.

- **`AnalyticsService` methods take a module name and a fixed event type, nothing else.** Do not add
  a parameters dictionary or a message back; the privacy page promises there is none.
- **`js/consent.js` is the only place Google Analytics is loaded**, and only after the visitor
  accepts. `sendGAEvent` asks the same answer, because the first-party Worker route would otherwise
  carry events for someone who declined. `Shared/ConsentBanner.razor` asks; `/privacy` lets it be
  changed; both go through `ConsentService`. Declining also removes the cookies and identifiers.
- **Cloudflare Web Analytics counts every visitor, and it is not in this repo.** Cloudflare injects
  its beacon into the HTML at the edge, and only for requests that look like a browser, so a plain
  `curl` does not show it and neither does the local server. No cookies or storage; measured on the
  live site, it sends the page address without `?` and `#`. It is outside the consent banner, and
  `/privacy` says so. This is the visitor count to watch; GA4 now covers only those who accept.
- **AdSense was removed and must not return as a bare script tag.** Measured: its request to
  doubleclick.net carried the full `location.href` INCLUDING the fragment, i.e. the inputs of a
  shared link (`#s=…`), and the sign-in callback has its tokens in the same place. GA4 strips the
  fragment. Check any third-party script for this before adding it.
- `Tests/PrivacyTests.cs` fails if a tracker tag returns to `index.html` or an event gains data.
- When something new is collected or stored, `/privacy` changes in the same commit.

**C–D. Head tags and structured data (Dec 2026): one place, and no page sets its own**

- **`SeoService.For(path)` works the tags out from the address**, and `Shared/PageHead.razor` in the
  layout applies them. Every page used to carry its own copy: eight had none and kept the previous
  page's canonical, the rest pointed it at the address without the slash, which only redirects. A
  new module needs its `ModuleMetadataService` entry and its sitemap line, nothing in the page.
- **An address with no entry is `noindex` and has no canonical** (sign-in, account, unknown).
- **Structured data is written only by `tools/generate-static-pages.mjs`.** Calculators are
  `SoftwareApplication`; databases and information pages are `WebPage`.
- **Never state a rating, a review count or a licence that does not exist.** The torsion and disc
  spring pages told search engines "4.8 from 150 ratings" with no ratings at all, copied from a
  template that stood in this section, and the databases declared a CC BY licence nobody had chosen.
- **`robots.txt` blocks `/_framework`, so the app does not start for a crawler that obeys it.** What
  it reads is the static HTML: the generated page, and on the home page the list `homeList` adds.
- `Tests/SeoTests.cs` compares the app with `index.html`, the sitemap and the generator.

### **Monetization Strategy**

**Current Status:**
- Google AdSense: Rejected (low traffic)
- Revenue: $0/month

**Recommended Approach:**

**Phase 1: Alternative Ads (Now - 3 months)**
```
Carbon Ads (Recommended):
- Target: Developers & technical professionals
- Format: Minimal, non-intrusive
- CPM: $2-5
- Setup: Quick (1 week)
- Requirements: Quality technical content ✓

Placement:
- Sidebar (desktop)
- Between results sections (mobile)
- Maximum 1 ad per page
```

**Phase 2: Freemium Model (3-6 months, 500+ users)**
```
Free Tier (Always Free):
✅ All calculation modules
✅ PDF export (with Mekanika branding)
✅ Basic material database
✅ 10 calculations/day
✅ Standard support (email)

Premium Tier ($9/month or $79/year):
✅ Unlimited calculations
✅ Calculation history (cloud storage)
✅ PDF export (unbranded, custom logo)
✅ Batch calculations
✅ Export to Excel/CSV
✅ Advanced material database
✅ Priority email support
✅ Early access to new modules
✅ API access (100 calls/day)

Target: 5% conversion rate → 25 paying users at 500 total users
Revenue: ~$200/month
```

**Phase 3: B2B Licensing (6+ months)**
```
Company License ($299/year):
- 10 user accounts
- White-label option
- Custom material database
- Dedicated support channel
- Training sessions (2 hours)
- Custom module development (additional)
- Invoice billing

Target: 3-5 companies
Revenue: $900-1,500/year
```

**Phase 4: Affiliate & Sponsorships**
```
Affiliate Partners:
- McMaster-Carr (components)
- Amazon Associates (engineering books)
- Engineering software (CAD tools)
- Bearing suppliers (SKF, FAG, Timken)

Sponsored Content:
- "Featured Material: [Company Steel Grade]"
- "Bearing Spotlight: SKF 6205"
- Native advertising
- Newsletter sponsorship (future)

Target: $50-100/month passive income
```

### **Module Verification Status**

> **Note:** An automated test-case framework (`Services/VerificationService.cs` and
> a `/verification` page) previously existed but was removed — the test cases were
> never actually executed against the engines, so they provided no real assurance.
> Do not reintroduce it without wiring the cases up to run for real.

**Nothing renders `IsVerified` today.** Grep it: the flag and `VerificationStandards` are set
on every `ModuleInfo`, and no page reads either. It is a source-level record of what has been
checked and against what, not a badge the visitor sees. Treat it as documentation until
something is built to display it — and if a badge is ever added, re-read each module's comment
first, because a stale one shipped for over a year saying gear-pair's scuffing was out of scope
after scuffing had been implemented.

**gear-pair is benchmarked against four KISSsoft reports** (Aug 2026): three generated with
ISO 6336:2006 Method B, and Tutorial 8, whose printed report is DIN 3990:1987 but whose
Figure 19 prints the ISO result. ~120 quantities diffed per case. Geometry, kinematics, forces,
tooth thickness, W_k, M_d and the DIN 3967 allowances agree to under 0,05 %; the strength chain
lands within 1 % of the ISO references when they are fed their own ISO 1328-1:1995 deviations,
and −1,8 % / −3,8 % on Figure 19 as run. The reports live outside the repo (they are the user's
own files, and `*.pdf` is gitignored) — the harness that drove them was a throwaway, per the
"verifying a change" note further down. Thirteen calculation errors came out of this exercise;
each is recorded above with the anchor that caught it.

**The fourth report (KISSsoft 2022 SP3, ISO 6336:2006; z 22/45, m_n 3, β 22,5°, a 110, x₁ 0,3087,
50 kW, ISO VG 320 at 70 °C) is the first run at an accuracy grade our own tolerances also speak —
ISO 1328-1:2013 grade 6 — so the edition mismatch that dominated the earlier comparisons is absent
here.** Everything upstream of the K factors agrees to under 0,5 %: x₂, every diameter, α_t, α_wt,
β_b, ε_α/ε_β/ε_γ, F_t/F_a/F_r, v, Y_F, Y_S, Y_β, Z_H, Z_E, Z_ε, Z_β, σ_F0 and σ_H0. It caught one
error and explained the whole of the rest:

- **K_Hα: q_α belongs outside the square root of Eq. (72), not inside it.** For ε_γ > 2 the
  standard reads `0,9 + 0,4·√(2(ε_γ−1)/ε_γ)·q_α`; it was implemented with q_α under the root.
  **The branches must meet at ε_γ = 2**, where the root is exactly 1 and Eq. (71) gives
  `0,9 + 0,4·q_α` — with q_α inside, the seam jumps (0,994 to 1,094 on this pair). That
  continuity is the anchor, and it needs no reference report. On this gear the rooted form gave
  1,111 against the report's 1,016; corrected, and fed the report's own K_Hβ, it gives 1,017.
  **Direction: √q > q below 1 and √q < q above it, so the old form was conservative for a heavily
  loaded pair and *not* conservative for a lightly loaded or coarse one** — where K_Hα weighs most.
- **The residual −8,7 % on S_F and −5,7 % on S_H is K_Hβ, and it is the deliberate omission.**
  The report declares "Tooth trace: with end relief" and "Position of contact pattern: favorable",
  which turn on B₁ = B₂ = 0,70 *and* the compensatory Eq. (53). Fed the report's own f_sh our f_ma
  comes out 12,73 µm against its 12,73 — identical — and our F_βx is then 1,33·f_sh + f_ma =
  19,19 µm against its 4,50 ≈ |1,33·B₁·f_sh − B₂·f_ma|. So the difference is entirely those two
  credits, both of which need a verified contact pattern that a web calculator cannot see. We stay
  on the additive Eq. (52) with B = 1, and the result is conservative.

Verification status is a single flag on `ModuleInfo` in
`Services/ModuleMetadataService.cs`:

```csharp
IsVerified = true,                                   // drives the module badge
VerificationStandards = new[] { "DIN 6885", "ISO 773" },
```

Set `IsVerified = false` for any module whose engine uses a simplified or
uncalibrated model, and record why in a comment next to the flag. Currently
`false` for: **clamp-connection** (split-hub model; single-slit lever effect not
modelled) and, since the Nov–Dec 2026 rounds, the three helical springs, both bearings,
internal-gear, disc-spring, single-bolt, key-connection, spline, gear-train, bolt-circle, planetary-gear and buckling — each with its reason in the
comment beside the flag.

The **bolt** module (`/bolt`, "General Bolt Calculator") was **deleted in Aug 2026**. It was a
369-line quick torque/preload tool that no menu, no home-page card and no sitemap entry ever
linked to — unreachable since it was written — and it carried no standard reference, so it sat
next to the VDI 2230 `single-bolt` module as an unverifiable second answer. Do not restore it
without deciding first what it is *for* that `single-bolt` is not.

**gear-pair was promoted to `true` in Aug 2026** — see the gear module section below.

**Badge CSS:**
```razor
<style>
.badge-success {
    background: #28a745;
    color: white;
    padding: 4px 12px;
    border-radius: 12px;
    font-size: 12px;
    font-weight: 500;
}

.badge-warning {
    background: #ffc107;
    color: #333;
    padding: 4px 12px;
    border-radius: 12px;
    font-size: 12px;
    font-weight: 500;
}

.badge-danger {
    background: #dc3545;
    color: white;
    padding: 4px 12px;
    border-radius: 12px;
    font-size: 12px;
    font-weight: 500;
}
</style>
```


### **3D Geometry Viewer**

A full-screen viewer that shows the geometry of a completed calculation, driven
by the user's own inputs. Live on every calculator except limits-fits and
tolerance-stack-up, where there is no part to show. The browser tests fail on a calculator
without one, unless its entry in `calculators.mjs` says `flat: true`.

**Added in Jan 2027, with the thirteen models that were missing:**

- **Sizes that are not an input are representative and the legend says so** (carrier, housings, nuts, legs).
- `H.gear`, `H.toothed`, `H.involute` and `H.twist` draw teeth, `H.arrow(to, dir, length, material)` a force,
  `sectionOutline(H, p)` a cross-section (moment of inertia and buckling share it).
- `camera.turn` turns the first view about the vertical; the exploded view steps back by itself.
- **`H.helix` is right-handed.** The compression spring was drawn left-handed before.
- **Measure gears for overlap, do not judge them by eye**: take the outlines from the shapes, count points of
  one inside the other. Every pair, train, ring and planet was checked that way, at several tooth numbers.
- `Parameters` with nested objects need lowercase names: only the top level is read case-insensitively.

**`mekanika3d.inspect(moduleKey, params)`** builds a module's geometry without opening the
overlay and returns each layer's bounding box in millimetres. This is how a new builder gets
checked — run it from the browser console and compare the boxes against the diameters and
face widths that went in. It does **not** use `Box3.setFromObject`: that transforms the eight
corners of each mesh's *local* box, so any rotated part reports the axis-aligned box of a
rotated box. The gear wheel, phased by −90° − 180/z, came back 7 % oversize and looked like a
geometry bug until the inspector was rewritten to walk real vertices. Whatever you do, do not
"fix" a builder against a number that tool produced without checking the tool first.

**Files:**
- `wwwroot/js/viewer3d.js` — scene, orbit, explode, transparency, legend + the
  per-module geometry builders. Loaded on every page (small); **lazy-loads
  three.js r128 from cdnjs only when a viewer is actually opened**, so the
  ~600 KB never lands on the initial page load.
- `Shared/Viewer3D.razor` — the button component.
- `.btn-3d` styles live in `wwwroot/css/modern-icons.css`.

**To add a module:**

1. Add a builder to `BUILDERS` in `viewer3d.js`, keyed by module url:
   ```js
   BUILDERS['taper-fit'] = function (THREE, p, H) {
       return {
           title: '...', legend: [{ color: '#9EA3AB', label: 'Shaft' }],
           layers:  { shaft: group },        // groups added to the scene
           explode: { hub: [0, 40, 0] },     // offset at full explode
           ghosts:  [hubMaterial],           // toggled by the transparency button
           camera:  { radius: 250, target: [0, 0, 0] },
           extra:   null                     // optional extra state button
       };
   };
   ```
   Shared helpers on `H`: `mat`, `ghost`, `annulus`, `annulusSector`,
   `shaftWithKeyways`, `prism` (extrudes a constant Shape along **X**),
   `lathe` (surface of revolution about **X**, for tapers/steps where the radius
   varies), `box`, `cylX`, `helix`. **All modules use X as the shaft axis.**

   **Angular conventions — the main footgun.** The two construction routes place
   angle 0 on opposite sides, and mixing them within one assembly silently
   rotates a part:

   | route | shape/theta angle 0 lands at | radial direction at angle a |
   |---|---|---|
   | `prism` (ExtrudeGeometry) | world **−Z** | `(0, sin a, −cos a)` |
   | `lathe` (LatheGeometry) | world **+Z** | `(0, −sin a, cos a)` |

   A bare `CylinderGeometry` matches `lathe` after `rotateZ(-pi/2)`, and matches
   `prism` after `rotateZ(pi/2)` then `rotateY(pi)`. Build every part of one
   assembly through the same route, or convert explicitly.

   The default camera looks from the **+Y/+Z** quadrant, so a cutaway should
   remove that quadrant to be open to the viewer: keep `[pi, 2.5pi]` with `prism`,
   or `[0, 1.5pi]` with `lathe`.

2. Drop the button into the results button-group:
   ```razor
   <Viewer3D Module="taper-fit" Parameters="@Build3dParameters()" />
   ```

3. Add `Build3dParameters()` returning an anonymous object whose keys match what
   the builder reads. Feed it real engine values — the viewer is meant to show
   *this* calculation, not a generic picture.

   **Parameter names are read case-insensitively, on purpose.** `IJSRuntime`
   serialises with `JsonSerializerDefaults.Web`, so every key is camelCased on the
   way out: `L`→`l`, `Da`→`da`, `Dm`→`dm`, `L0`→`l0`, `Dhub`→`dhub`. Builders read
   `p.L`, `p.Da`… so an uppercase key arrived as `undefined` and `num()` silently
   substituted a hardcoded default — the viewer drew a plausible model that was
   **not** the user's calculation. It shipped that way on all four viewers, worst on
   compression-spring where almost every key is uppercase. `caseInsensitiveParams`
   in `viewer3d.js` now bridges both spellings, so neither side has to remember.
   Two keys differing only in case are indistinguishable after serialisation — the
   viewer logs a console warning if a builder is ever given such a pair.

   (Third time this serialiser-defaults trap has bitten; see also the `jsonb`
   round-trip rule in the custom-library section.)

**Measurement tool:** the "Measure" button lets the user click two points on the
model and reads out the straight distance plus its **axial (ΔX)** and **radial**
components. Model units are millimetres — builders are fed engine values directly,
so no scaling is applied and hit points are real dimensions. Measurements are
cleared whenever the geometry moves or changes (explode toggle, spring state).

The cursor **snaps** to real corners first, then to the nearest point along an
edge, and only falls back to the plain surface point — a hover marker shows what
will be picked (teal = corner, yellow = edge, grey = surface). The snap targets
come from the same `EdgesGeometry` overlays that draw the visible outlines, so
"what you can see" and "what you can snap to" are always the same set. `buildEdges`
rebuilds both after any geometry change; keep `EDGE_ANGLE` (24°) and mesh facet
counts consistent — a cross-section with facets coarser than the threshold (e.g.
a tube with <16 sides) floods the snap list with tessellation seams. Highlight
bands (the contact-interface meshes) are tagged `userData.noEdges` so they neither
draw outlines nor act as snap targets.

**Rules:**
- Never draw something the calculation does not know. Where a dimension is not an
  engine input (e.g. hub OD in key-connection), use a clearly representative value
  and say so in the legend.
- Interference and clearance are microns — do not fake a visible gap. Show the
  interface as a highlighted band with the pressure in the legend instead.
- **Build every part of an assembly through the same construction route.** This
  has bitten twice: the key ended up 90° from its keyway because it was placed as
  a plain `Box` instead of an extruded profile, and the interference-fit contact
  band sat 90° from the cutaway because it used a raw `CylinderGeometry` rotation
  while the shaft and hub used `prism`. See the convention table above.
- **Verify a new builder numerically**, since the geometry cannot be eyeballed from
  a terminal: run `mekanika3d.inspect`, check layer bounding boxes against the inputs,
  and confirm every layer of a cutaway leaves the *same* quadrant empty.
- **A bounding box cannot tell you the cutaway quadrant is empty**, and reading it that way
  is how you convince yourself a sector is a full revolution. The sweep *ends* on the two
  axes that bound the missing quadrant, so a correct cutaway still reports `max y = +r` and
  `max z = +r`. Walk the vertices and count the ones with `y > ε` **and** `z > ε` — that
  number has to be 0, for every layer and every state. The disc-spring column was checked
  this way (2984 vertices × 3 states, 0 hits).
- **`num(v, dflt)` rejects anything ≤ 0 and substitutes the default.** That is right for a
  diameter and wrong for every signed input — a profile shift of −0.2 would silently become
  0 and draw a different gear. It is equally wrong for a value whose **zero is meaningful**:
  the disc spring's deflection s = 0 *is* the free state, and `num` would have replaced it
  with the working deflection. The gear builder carries a local `snum` for x and β and the
  disc-spring builder carries one for h₀ and s; any new builder taking a signed or
  legitimately-zero value needs the same.
- **`camera.radius` is a FLOOR, and a generous one wins.** `fitCamera()` takes the larger of
  it and the radius that actually encloses the geometry, so a floor copied from a bigger
  module leaves the part small in the middle of the frame — the disc spring filled 8 % of the
  pane at `max(De*2.6, …, 140)` and 20 % at `max(De*1.8, …, 90)`. Measure it: render the spec
  offscreen and count the pixels that are not the `#1a1d23` background.
- **`wwwroot/index.html` carries `js/viewer3d.js?v=N`, and adding a builder means bumping
  it.** A returning visitor otherwise keeps the cached file, and a cached viewer that lacks
  the new builder answers the button with "No 3D view is defined for this module yet" — the
  work looks like it never shipped. Bumped to `v=4` for the disc spring, `v=5` for the gear
  pair's helix hand, `v=7` for the models of Jan 2027.
- **The gear pair's meshing phase is a tooth centre against a space centre** on the line of
  centres. A tooth is symmetric about its own centre, so the neighbouring space centre sits
  exactly half a pitch away *at every radius* — which is what makes one construction correct
  for a profile-shifted pair too, where the reference circles are not the ones in contact.
  Check it by confirming the wheel's tooth 0 lands 180/z₂ degrees off the line of centres.

**The disc-spring column is the whole stack, built one way** (Nov 2026). `i` sets of `n`
discs, every part through `lathe`, every sector `[0, 1.5π]`. Four things decide what it draws:

- **The meridian is a parallelogram with AXIAL sides of t′**, so one disc stands h₀ + t′ = l₀
  tall — exactly the l₀ the results table reports, which is also what makes the column come
  out at the engine's own `StackFreeLength` and `Position2.StackLength`. The price is that the
  thickness measured *perpendicular* to the flanks is t′·cos φ rather than t′ (0,4 % at the
  module's worked example, φ = 5,25°). The other way round — draw t perpendicular and let the
  height follow — puts the column at a length the page never prints, which is worse.
- **Parallel discs nest offset by the MATERIAL thickness t, not by t′.** That is what makes a
  parallel set l₀ + (n−1)·t tall, and it is the same distinction the disc-spring section
  records for the engine. With ground contact surfaces (t′ < t) the section is drawn at t′ and
  the legend says so; the ground flats themselves are not an engine input, so they are not
  drawn.
- **Successive sets alternate, and the alternation is the thing worth looking at.** One `toX`
  per set maps a single construction into world X for either orientation, so an inverted set
  is not a second code path (and is not `scale.x = -1`, which flips the normals). Check it on
  the end radii: an upright set shows D_e/2 at its bottom and D_i/2 at its top, the next shows
  D_i/2 at its bottom — inner edge to inner edge — and the one after that meets outer to
  outer. The two colours in the legend are there so this reads at a glance.
- **The working deflection is the state drawn first**, with free and flat on the state button;
  `extra.apply` rebuilds the discs at the new cone rise and the shared code re-runs
  `buildEdges()`. At flat the column lands on the engine's `StackSolidLength` (i·n·t), which
  is a free check on the whole chain. D_e and D_i are held constant as the disc flattens — a
  real section rotates about its neutral radius — and the guide pin or sleeve is not drawn,
  both stated in the legend.

### **Shareable Calculation Links**

Every calculation module can produce a link that reopens it with the same inputs.
Live on **every calculator** (single-bolt since 24 Dec 2026). No account and no backend — the
inputs ride in the URL fragment and the recipient's browser re-runs the engine.

`Tests/ShareStateTests.cs` guards two of the rules below on every page that restores a link: no key
is read without being written, and nothing is set after the first await of `OnInitializedAsync`
(the restore race). For single-bolt it also checks that every `@bind` field is in the link.
**A material the recipient does not have stays empty on single-bolt**, as on the shaft: Calculate
names it and asks, because a stand-in would change the permissible pressure without saying so.

**Files:**
- `Services/CalculationState.cs` — a module's inputs as a neutral string map, plus
  the compact wire format (`<version>~<module>~key=value;key=value`). Deliberately
  not JSON: ~half the size once base64'd, and no serialiser/trimming concerns.
- `Services/CalculationShareService.cs` — builds the link, reads it back, base64url,
  clipboard. Payload lives in the **fragment** (`#s=…`), never the query string, so
  it does not hit server logs / GA, does not disturb the 404.html SPA rewrite, and
  leaves the canonical URL intact for SEO.
- `Shared/ShareCalculation.razor` — the "Share Link" button + copy panel.
- `Shared/SharedCalculationLoader.razor` — headless; owns the restore plumbing so it
  is not repeated in twelve pages. Restores on first load **and** on a fragment-only
  navigation (a link pasted while the page is already open — the SPA does not reload).
- `wwwroot/js/share.js` — clipboard + fragment clearing only.
- `wwwroot/404.html` + the restore script in `wwwroot/index.html` — the deep-link
  handshake every shared link depends on. **See the rule below before touching either.**

**The GitHub Pages deep-link handshake.** GitHub Pages has no SPA rewrite: it serves
`404.html` with an HTTP 404 for `/key-connection`, `/key-connection#s=…` and
`/auth/callback#access_token=…` alike. `404.html` stashes `location.href` in
`sessionStorage.redirect` and sends the browser to `/`; `index.html` restores it with
`history.replaceState` **before Blazor boots**, so the router and the auth callback see
the original path and fragment.

- **The redirect must be script-driven (`location.replace`).** It shipped once relying
  on `<meta http-equiv="refresh">` alone. Browsers may delay or ignore that hint: deep
  links intermittently stalled on "Redirecting…" without ever requesting `/`, which
  silently broke *every* Share Link and *every* Google sign-in for weeks. `<noscript>`
  meta refresh is the fallback, not the mechanism. The deploy workflow greps for both
  halves of the handshake.
- **Both `sessionStorage` accesses stay in `try/catch`.** Storage throws outright when
  it is blocked; in `index.html` that exception would run before Blazor boots and take
  the whole site down for that visitor.
- **`404.html` must not redirect when `location.pathname` is already `/`** — otherwise a
  misconfigured root would spin forever.
- **The dev server hides all of this.** `dotnet run` rewrites unknown paths to
  `index.html`, so `404.html` never executes locally and deep links appear to work no
  matter how broken the handshake is. Test against a server that actually 404s.
- **Closed (Aug 2026): module URLs no longer 404.** `tools/generate-static-pages.mjs`
  runs after `dotnet publish` and writes `<route>/index.html` for every URL in
  sitemap.xml, so Pages answers `/interference-fit/` with 200 and the slash-less form
  only 301s to it. Each page carries its own title, description, canonical, OG/Twitter
  tags and a `SoftwareApplication` JSON-LD, none of which need JavaScript — which is
  what social and non-Google crawlers see. See the section below before touching it.
  `404.html` still serves everything not in the sitemap (`/login`, `/account`,
  `/my-calculations`, `/auth/callback`, `/spring`), and its `noindex` is
  correct for exactly those.

### **Module Reference Content (the SEO sections)**

The section under a calculator — what it computes, where the inputs come from, a worked
example, an FAQ. Live on **all calculators** (twenty-two since Jan 2027); the mechanism is per-module and
optional, so a module with no content file simply gets no section.

**Every number in every worked example was read off the running page, not out of a textbook.**
The harness drives the real calculator in a real browser — fill the form, press Calculate, read
the result tables — which is the only way to source numbers for `ball-bearing` and
`roller-bearing`, whose arithmetic lives in the Razor component rather than in an engine. Each
content file's header comment records the exact inputs used; re-run them if an engine changes.
Secondary claims in the prose ("halve this and it falls to…") were run too, not computed by
hand — three of them came back different from the estimate and were corrected before shipping.

**The text lives in exactly one place: `wwwroot/content/<module-key>.html`**, a plain HTML
fragment. Two consumers read it and neither owns it:

- `tools/generate-static-pages.mjs` inlines it into the pre-boot HTML, which is what a
  crawler that does not run JavaScript sees.
- `Shared/ModuleContent.razor` fetches the same file once Blazor has replaced `#app`, so a
  visitor sees it too. Fetch failure is silent — a missing reference section is not worth an
  error box over a working calculator.

Writing the markup into the `.razor` page instead would leave the static page with nothing,
which is the situation the generator exists to fix. A module with no content file simply gets
no section, which is how this rolls out one module at a time.

**Everything but the opening section sits in a `<details>`, and that is deliberate.** Content
collapsed in the HTML is indexed normally — Google has said so since mobile-first indexing.
What is *not* indexed is content fetched on click, which is exactly why this is one static
file rather than a lazy load. Only the first heading is open; the calculator stays the
subject of the page.

**Styles are in `modern-icons.css`, never a page `<style>` block.** The usual reason applies
(a Razor `<style>` only reaches the DOM once its page has rendered) and a second one is
specific to this content: the static copy is on screen *before Blazor exists*, so a
page-scoped block would leave it unstyled for exactly the visitors it was written for.

**The card spans the calculator grid, and the two consumers emit identical markup.** It is
grey (`#edf0f4`, biased slightly toward `--primary`) so it reads as reference material next
to the white data cards; a flat neutral disappears against the `#f8f9fa` page.

**There is no `max-width` on the card and none on anything inside it.** The card fills
`.main-content` exactly as `.form-grid` above it does, and the prose, the equation block and
the symbol table each fill the card. Both caps that were tried are recorded here because the
first one looked right in testing and was wrong:

- **A `max-width: 1200px` on `.module-content` is wrong.** At a 1440px window `.main-content`
  is only 1140 wide, so the cap does nothing and the card looks correct — which is exactly
  how it passed review. On a wider monitor the grid goes past 1200 and the card stops there
  and centres itself, ending up visibly narrower than, and offset from, the grid it is
  supposed to line up with. **Check this one at 2000px, not at 1440.** If a cap is ever
  wanted back it has to be expressed against the grid, not as a fixed pixel value.
- A reading measure on the prose (74ch) and on the wide blocks (880px) was also tried and
  rejected: it is better typography in the abstract, but it leaves most of a wide card empty
  and reads as a layout that failed to fill.

**The one legitimate cap is `#app > .module-content`, and it exists only for the generated
static page.** There Blazor has not booted, so `.main-content` does not exist and the card is
a direct child of `#app` with nothing constraining it — it ran the full width of the window
for a crawler and for a visitor with JavaScript off. The child combinator is what keeps the
rule off the Blazor tree, where the card sits at
`#app > .page > main.main-content > .module-content`. Those two chains are the only reliable
way to tell the two renderings apart in CSS; keep them in mind before restructuring either.

**Do not fix any of this with a wrapper `<div>`.** A wrapper has to be written twice — once in
the Razor component and once in the generator — and the point of this feature is that those
two emit the same markup from the same file. It shipped once with a `.container` wrapper in
both, and `.container` is not defined anywhere in the CSS.

`build-preview.mjs` (in the scratchpad, not the repo) rebuilds the review artifact by inlining
the real stylesheets and the real content file, so a preview cannot show something the deploy
does not. It renders at 1140px, i.e. a 1440px window — which is why it did not show the cap
bug either. Preview at more than one width.

**Every number in a worked example comes from running the engine**, not from a textbook and
not from memory. The interference-fit example is `InterferenceFitEngine` driven with Ø50
H7/s6, C45/C45, L 60, D_a 90, Rz 6,3, µ 0,12, 250 Nm. A reader who types those inputs must
get the numbers they just read. Re-run them if the engine changes.

**On quoting standards.** Citing a standard by number, stating that the calculation follows
it, and using its method are all fine — methods are not copyrightable. Reproducing its
tables is a different question, and the site already embeds several (`Iso286.cs`,
`Iso6336Material.cs`, `Din3967.cs`, `Iso1328Tolerance.cs`, DIN 6885 in
`KeyConnectionEngine`). That exposure predates this content and is worth a lawyer's opinion
before the site gets much more visible; do not add to it casually.

### **Static Page Generation (the 404 fix)**

`tools/generate-static-pages.mjs`, run by the deploy workflow straight after
`dotnet publish`. Four rules, each of which is the reason something is written the
way it is:

- **The shell is the *published* `index.html`, transformed — not a second template.**
  A parallel copy of that `<head>` would drift the first time a script or a `?v=`
  changes, and nothing would show it. Every replacement asserts it matched exactly
  once, so a restructured `index.html` fails the build instead of quietly emitting
  pages that have lost their canonical.
- **Metadata comes from `ModuleMetadataService.cs`, the route list from `sitemap.xml`.**
  One source of truth each, and they check each other: a sitemap URL with no module
  entry is a hard error. A hand-maintained JSON copy with a "keep in sync" comment is
  precisely the drift this repo keeps getting bitten by. Metadata with no sitemap entry
  is only *reported*, never silently dropped — an unreachable page is a decision for a
  human, not something a build step should bury. `/bolt` was the one entry this caught, and
  it was deleted rather than published.
- **Canonical, `og:url` and sitemap all use the trailing-slash form.** That is the URL
  Pages answers with 200. Pointing the canonical at the slash-less form makes a crawler
  follow a 301 and then be told the page it came from is the canonical one — a mixed
  signal for nothing.
- **The trailing-slash normaliser must keep `location.search` and `location.hash`.**
  Blazor's router does not match `/interference-fit/`, so each generated page rewrites
  the URL with `history.replaceState` before `blazor.webassembly.js` loads. A shared
  calculation is `/key-connection#s=<payload>` and the fragment *is* the payload: it
  rides through the 301 (browsers carry a fragment when the target has none) and has to
  ride through the rewrite too. Verified in a real browser, not just by reading it.

`<base href="/" />` must stay `/`. The generated files live one directory down, so
every relative asset path resolves through it; rewriting it per directory would 404
the whole framework.

**This is the same state layer cloud-saved calculations will use** (`inputs` jsonb).
Build/apply once per module, reuse for links, localStorage, and Supabase.

**To add a module:**

1. Drop the loader in at the top level (not inside an `@if`, or it won't init on the
   input-form view):
   ```razor
   <SharedCalculationLoader Module="taper-fit" OnRestore="ApplyShareState" />
   ```
2. Add the button to the results button-group:
   ```razor
   <ShareCalculation Module="taper-fit" State="@BuildShareState()" />
   ```
3. Add an `openedFromSharedLink` flag (shows the "Opened from a shared link" banner),
   reset it in `ClearForm`, and write `BuildShareState()` / `ApplyShareState()`.
   `ApplyShareState` **must be `async Task`** and end by calling the module's own
   `Calculate()` so the recipient lands on the results. `OnRestore` is an
   `EventCallback`, so Blazor re-renders automatically — do not add `StateHasChanged`.

**Rules — these are the ones that actually bit:**
- **Store by name/designation, never by list index.** Materials go in by `Name`,
  bearings by `Designation`, gears by `"Name - HeatTreatment"`, shapes by enum name.
  Inserting one row into a lookup would otherwise silently repoint every existing
  link at the wrong item. Resolve back to an index on restore, falling back to the
  current value when the name is unknown.
- **Store inputs only, never results.** The engine re-runs, so a months-old link
  reflects the current (possibly corrected) engine — important while several are
  still `IsVerified = false`.
- **Every getter takes the current value as its fallback**, so a link written by an
  older build that lacked a key leaves that field at its default, not zero.
- **Order matters when a handler resets fields.** Call the driving handler *first*,
  then reapply stored values it would have cleared: hook type before raise/thread
  (extension spring), load type before working lengths (compression spring), bearing
  type + contact-angle filter before locating the bearing, `OnShapeChanged` before
  the section dimensions, `UpdateTolerances` / `OnTaperChanged` before custom
  deviations / ratio. For values a lookup overwrites (bearing ratings, material G/Rm,
  gear x2), reapply the stored value afterwards so a manual override survives.
- **Validate dropdown values against their option set** on restore, or an unknown
  value leaves the `<select>` rendering blank.
- **Adding the loader after the page-header `</div>` has twice produced a stray
  duplicate `</div>`** (TaperFit, TorsionSpring) — check the header still balances.

### **Custom Library Entries**

Signed-in users can add their own entries to the reference libraries. Live for
**materials** and **bearings**; the table and service are already shaped for bolts.

**Files:**
- `supabase/library_items.sql` — one table for every library, kind-tagged
  (`material` | `bearing` | `bolt` | `gear-material`), `data` jsonb in the shape of the C# model,
  `name` duplicated into its own column purely to carry a case-insensitive unique
  index per (user, kind). 4 RLS policies, same pattern as `calculations`.
  **Run it once in the SQL editor after `schema.sql`.**
- `Services/CustomLibraryService.cs` — PostgREST CRUD + `RefreshAsync()`, which
  pushes the loaded items into the static providers.
- `Services/MaterialService.cs` — `SetCustomMaterials()`, `CustomMaterials`,
  `IsBuiltInName()`; `GetMaterials()` now returns built-ins **then** customs.
- `Services/BearingService.cs` — the four catalogue lists are now merged views over
  private `_…BuiltIn` fields; `SetCustomBearings()`, `IsBuiltInDesignation()`, and
  the `Type…` constants.
- `Models/LibraryItem.cs` (the row), `Models/Material.cs` and the three bearing
  classes (`CustomId` / `IsCustom`), `Models/CustomBearingDraft.cs`.
- `Pages/Materials.razor`, `Pages/Bearings.razor` — add / edit / delete, "Mine"
  badge on custom rows. Shared styles (`.entry-form*`, `.badge-custom`,
  `.row-actions`) live in `modern-icons.css`, **not** in a page `<style>` block —
  a Razor `<style>` only reaches the DOM once that page has been visited, so a
  user landing straight on `/bearings` would get an unstyled form.

**Bearings are three model classes, not one.** `Bearing` (deep groove ball +
cylindrical roller), `TaperedBearing` (+e, Y, Y0) and `AngularContactBearing`
(+contact angle, X, oil-lubricated speed). `CustomBearingDraft` is the form's union
of all three and converts on save; the stored payload's own `type` field is the
discriminator `RefreshAsync` reads back. The `Bearing` shape covers two families, so
its `Type` is what splits them.

**Load timing is the whole design.** `Program.cs` awaits `library.RefreshAsync()`
*before* `RunAsync()`, and re-runs it on `AuthStateChanged`. That is what lets every
consumer stay synchronous — pages call `MaterialService.GetMaterials()` in
`OnInitialized` and the list is already complete. Do not make the calculators await
a library load.

**Rules:**
- **Pin one `JsonSerializerOptions` to both ends of the `data` round-trip.** The two
  defaults disagree: `JsonContent.Create` writes with `JsonSerializerDefaults.Web`
  (camelCase), while `JsonElement.Deserialize<T>()` with no options matches property
  names case-*sensitively* against PascalCase. Nothing throws — every property just
  reads back as its default. This shipped once: saved materials came back with a
  blank standard and 0 for every number. `CustomLibraryService.LibraryJson` exists
  for this; use it for every read and write of `data`.
- **Custom entries go after the built-ins, never interleaved.** Pages bind material
  dropdowns by *index*; a built-in changing position would silently repoint an
  in-progress calculation at a different material.
- **A custom entry may not take a built-in's name** (`IsBuiltInName`, enforced in
  `SaveMaterialAsync`). Name is the key everywhere — share links, saved calculations,
  `MaterialService.GetMaterial(name)` — and a shadowed built-in would resolve
  differently for different users.
- **Signed out clears the custom list.** `RefreshAsync` with no token empties it
  rather than leaving the previous user's entries in a shared browser's dropdowns.
- **The edit form binds to a copy**, never to the instance in the list — a half-typed
  or failed edit must not reach the calculators.
- **Validate at the source.** The engines divide by yield strength, E, ν and
  permissible surface pressure; a zero there surfaces much later as a nonsense safety
  factor rather than an error.
- **Share links carry the material by name only.** A recipient without that custom
  material falls back to their own selection (see the share-state rules above) — the
  Materials page says so under the form. Do not "fix" this by embedding material
  properties in the link.

**Gear materials are a fourth kind, not a flavour of `material`.** `Models/Material.cs` has
no field for an ISO 6336-5 classification, and a gear grade's σ_Flim / σ_Hlim are *derived*
from that classification rather than entered — so `GearMaterial` (in `GearPairEngine.cs`) is
its own model with its own merged provider. Three things are specific to it:

- **`supabase/library_items_gear_material.sql` must be run once**, after `library_items.sql`.
  The original `kind` CHECK only allowed three values; this widens it. Everything else
  (indexes, the four RLS policies) already covers the new kind.
- **The key is `GearMaterial.Label` — `"Name - HeatTreatment"` — not the bare name.** C45
  appears twice among the built-ins with different treatments, so the name alone is
  ambiguous. That label is what the `name` column stores, what the unique index enforces,
  what share links carry, and what the gear page's dropdown resolves by. `GearPair.razor`
  formats it in exactly one place (`Label`) for this reason; a second `$"{Name} - {Heat}"`
  anywhere is how the two would drift and start resolving links to the wrong grade.
  `ToGearMaterial` splits it back on the **last** `" - "`, so a name that itself contains a
  dash survives the round trip.
- **`SetCustomGearMaterials` calls `ApplyIso6336Strength()` on the way in.** The stored jsonb
  carries the classification, not the stress numbers, so skipping this leaves σ_Flim/σ_Hlim
  at 0 — and the engine divides by them, so every safety factor for that grade comes out 0.
  The built-ins get the same treatment in the static constructor.

**Sessions and the paused project (Dec 2026).** The Supabase project is on the free plan, which
pauses it after about a week with too few queries; the hostname then stops resolving. Three rules
follow:

- **Only a refusal by the server ends a session** (400/401/403 on the token refresh). No answer
  keeps it. Clearing on any failure signed out every returning user while the project was paused.
- **"Could not read" is never shown as "empty".** `ListAsync` returns null on failure, and the
  library keeps the entries already loaded for the same user, because pages bind materials by index.
- **`supabase-keepalive.yml` queries the database every six hours.** It cannot wake a paused
  project; a failed run (GitHub e-mails it) means someone has to press Resume in the dashboard.

`AuthStateChanged` fires when the user changes or the service comes back, not on a token refresh.
`Tests/SessionTests.cs` covers these. `profiles.plan` is not writable by users
(`supabase/profiles_lockdown.sql`); a new column there is read-only to them until it is granted.

**To add bolts:** the table already allows the kind. `BoltService` still exposes
`public static List<…>` properties read directly by the pages — those need to become
merged accessors over private built-in fields first, exactly as `BearingService` now
does. Then extend `RefreshAsync`, and reuse the `Bearings.razor` UI shape (it is the
richer of the two: type selector plus conditional fields).

**Dropdown label convention:** every module's material select renders
`materials[i].ToString()` — `"C45 (EN 10083)"`, or just the name when the grade has
no standard. Do not go back to `.Name`; the standard is what disambiguates two
grades sharing a name. Where a select binds by value rather than index
(`SingleBolt.razor`), the **value stays the bare `Name`** — share links, saved
calculations and `GetMaterial(name)` all resolve by it.

### **Cylindrical Gear Pair — the standards chain**

The gear module is the site's deepest calculation and is meant to stay that way. The
engine is deliberately thin: `GearPairEngine` sequences the steps and holds the
inputs/outputs, while every standard's equations live in their own service so each
file can be read against the clause it implements.

| service | covers |
|---|---|
| `Iso6336DynamicFactor.cs` | K_V — ISO 6336-1 Clause 6, Method B (stiffness, resonance, speed ranges; two resonance speeds for a train) |
| `Iso6336FaceLoadFactor.cs` | K_Hβ, K_Fβ — ISO 6336-1 Clauses 7.5 (Method C) and 7.6, incl. the Eq. (56) floor on F_βx |
| `Iso6336ShaftDeflection.cs` | f_sh — ISO 6336-1 Eq. (57)/(58) with the Figure 13 constant K′ |
| `Iso6336TransverseFactor.cs` | K_Hα, K_Fα — ISO 6336-1 Clause 8, with the 8.3.3/8.3.4 limits |
| `Iso6336ToothForm.cs` | Y_F, Y_S — ISO 6336-3 Method B, 30° tangent construction |
| `Iso6336SurfaceFactors.cs` | Z_B/Z_D, Z_E, Z_L/Z_v/Z_R — ISO 6336-2 Clauses 6, 7, 12 |
| `Iso6336LifeFactors.cs` | Y_NT/Z_NT, Y_δrelT, Y_RrelT, Y_X, Z_X, Z_W |
| `Iso6336Material.cs` | σ_Flim, σ_Hlim from ISO 6336-5 Table 1 (A·hardness + B) |
| `Iso1328Tolerance.cs` | flank tolerances, ISO 1328-1:2013 |
| `Din3967.cs` | tooth thickness allowance / tolerance series, DIN 3967:1978 Tables 1 & 2 |
| `Iso13989FlashTemperature.cs` | scuffing, ISO/TR 13989-1 flash temperature method |
| `Iso13989IntegralTemperature.cs` | scuffing, ISO/TR 13989-2 integral temperature method |
| `Iso15144Micropitting.cs` | micropitting, ISO/TR 15144-1 Method B |
| `GearToothMeasurement.cs` | tooth thickness, span W_k, over-balls M_d, chordal, backlash |

**The tooth thickness can be specified seven ways** (`ToothThicknessAllowanceMode`), all
converted to A_sne/A_sni on the way in: the automatic ISO/TR 10064-2 minimum, a DIN 3967
zone, the allowances themselves, j_bn, j_wt, j_r, W_k limits or M_d limits. The split that
matters: **backlash is a property of the pair**, so it fixes only A_sn1 + A_sn2 and needs a
`BacklashSplit` rule; **W_k and M_d are measured on one gear** and invert per gear with no
split. New enum members are appended, never reordered — the mode rides in shared links by
name.

**Rules — these are the ones that actually bit:**

- **The tip alteration coefficient k is not the tip chamfer.** k (`TipAlterationSource`)
  moves the whole tip circle in by k·m_n to restore the clearance profile shift ate; a tip
  chamfer leaves d_a alone and only shortens the usable involute. The anchor for k:
  substituting k = y − Σx into c = a − d_a1/2 − d_f2/2 collapses to c = m_n(h*_fP − h*_aP)
  exactly, for any shifted pair. Default stays `None` so links written before k existed
  still reproduce their own numbers.
- **"D_M = 9,297 ≈ 9" means measure with the 9 mm ball.** Verifying against the DIN 3967
  Clause 5 example with the *best* size instead of the ball actually used put M_d out by
  0.9 mm and looked like an engine bug. With the right ball the module reproduces the
  standard's published dimensions to under 1 µm (pinion M_d 117.7096 vs 117.710, wheel
  508.057 vs 508.058, wheel W_k 177.6544 vs 177.654).
- Our best-size ball differs from that example's (9.557 vs 9.297) because we target
  mid-flank rather than the reference cylinder — see the rule further down. That is a
  deliberate difference, not drift.
- **Both permitted limits sit below nominal**, and each gear has its own mean allowance.
  Checking the wheel against the pinion's mean is how a passing implementation looks broken.

- **Never apply Y_ε together with ISO 6336-3 Method B.** Method B applies the load at the
  *outer point of single pair tooth contact*, so load sharing is already inside Y_F. Y_ε
  belongs to the DIN 3990 Method C scheme, where the load sits at the *tip* (Y_Fa, Y_Sa)
  and Y_ε corrects afterwards. Mixing them shipped once: σ_F0 came out 29 % low and every
  tooth root safety factor was ~40 % too high. The two schemes were cross-checked against
  each other and against the classical Lewis form factor — all three agree at ~122 MPa for
  the default gear; the mixed version gave 86 MPa.
- **Every curve is anchored, not eyeballed.** Y_NT/Z_NT, Y_RrelT, Y_X, Z_X, Y_B and Y_DT
  each reproduce their standard's own tabulated end points (e.g. Y_DT = 0.701 at
  ε_αn = 2.5). Y_RrelT is the one to be careful with: Rz = 10 µm is the reference
  roughness and the standard names 1.000 there, but Table 4's three expressions
  actually land on 1.00100, 1.00164 and 0.99436. This note used to record 1.000 as
  exact, and a test asserting it to three decimals fails against correct code. If you touch a
  constant, re-check the anchor — that is what makes these trustworthy rather than plausible.
- **`f_sh` is never silently zero.** Shaft deflection dominates K_Hβ — on the default gear,
  12 µm takes it from 1.76 to 3.02 — so `ShaftDeflectionSource` makes the choice explicit:
  *Calculated* (ISO 6336-1 Eq. 57 from span, offset, diameter and the Figure 13 arrangement),
  *Manual*, or *Neglected*. Calculated is the default, and when the shaft dimensions are left
  blank the engine stands in a representative shaft (l = 3b, d₁/d_sh = 1.15) **and says so in
  the results**. Never make Neglected the default again: this module does not model shafts,
  but pretending they are rigid is the one answer that is always wrong.
- **The Eq. (56) floor on F_βx was missing and is non-conservative when omitted.** Both
  Eq. (52) and Eq. (53) carry `F_βx ≥ F_βx,min = max(0.005·F_m/b, 0.5·f_Hβ)`. Only the
  additive Eq. (52) is implemented — Eq. (53) is the compensatory branch and is only allowed
  once a favourable contact pattern has been *verified*, which a web calculator cannot do.
- **The "best size" ball targets mid-flank, not the reference cylinder.** The textbook rule
  (contact at the reference cylinder) only works for an unshifted gear; on a positively
  shifted one it picks a ball that never reaches past the tip, so the measurement cannot
  physically be taken. Same target as the span measurement.
- **Allowances are negative, and the "nominal" W_k / M_d is the zero-allowance theoretical
  value.** Both permitted limits therefore sit *below* nominal. The results label them
  "Largest/Smallest Permitted (at A_sne/A_sni)" for exactly this reason — "Upper/Lower
  Limit" next to a larger nominal reads as a bug.
- **M_d limits are recomputed, not differentiated.** `MdForThicknessDeviation` re-runs the
  whole involute solve with the thinned tooth. Exact, and no linearisation to get wrong.
- **Status text uses literal characters, never HTML entities.** Razor escapes the strings it
  renders, so a `GetSafetyStatus` returning `"&#10003; OK"` puts that text on the page
  verbatim. This module shipped that way. Use `"✓ OK"` / `"⚠️ Marginal"` / `"❌ FAIL"`,
  matching KeyConnection.
- **ISO 1328-1 edition mismatch is real and is surfaced in the UI.** Tolerances use the 2013
  edition (classes 1–11); ISO 6336-1:2006 normatively references the 1995 edition (grades
  0–12). The numbering and formulae differ. Do not silently equate them.

**Six more, found in Aug 2026 by benchmarking against KISSsoft Tutorial 8** (z 16/43,
m_n 1.5, β 25°, a 48.9, x₁ 0.3215 — the engine driven with the tutorial's exact inputs and
~120 quantities diffed against its printed report). Geometry, kinematics, forces and the
control dimensions already matched to under 0.1 %; every one of these was in the strength
chain, and four of the six were **non-conservative**:

- **Z_NT has two rows in ISO 6336-2 Table 2, and only the optimistic one was implemented.**
  The steel/hardened group splits on whether pitting is acceptable on the finished flank:
  the knee sits at **5×10⁷** cycles normally and at 10⁹ only when it is. At 1.1×10⁸ cycles
  that is Z_NT = 1.00 versus 1.13 — σ_HP inflated 13 %, and the module reported S_H = 1.30
  for a pair the reference rates 1.15. The conservative row is the default;
  `LimitedPittingPermissible` selects the other. Anchor: exponent ln(1,6)/ln(500) = 0,075627
  reproduces Z_NT = 1,0135 at N = 4,186×10⁷.
  **An anchor test against the curve you chose to implement cannot tell you the curve is the
  wrong one.** That is how this survived an earlier review that called it verified.
- **Y_F and Y_S describe the tooth that is *cut*, not the nominal one.** Feed them
  x_E = x + A_sne/(2 m_n tan α_n), not x. The nominal tooth is thicker, so s_Fn came out
  high, the 30° tangent point too high, and σ_F0 ~4 % low — on the unsafe side. This is why
  `CalculateMeasurements()` runs **before** `CalculateToothRootStrength()` in `Calculate()`:
  the allowances must be resolved first. Do not reorder them back. `Iso6336ToothForm` was
  never wrong — fed x_E it reproduces the reference's s_Fn, q_s and Y_F·Y_S to 0.25 %.
- **C_B in ISO 6336-1 Eq. (86) references h_fP = 1,2 m_n, not 1,25.** It shipped with 1,25,
  which made the factor exactly 1,000 for the ISO 53 profile A rack nearly every gear here
  uses — i.e. the factor did nothing for the common case, which is the tell. Correct value
  0,975; c′ and c_γ were ~2,5 % high, carrying into K_V, K_Hβ and K_Hα.
- **K_Bγ belongs in w_Bt in *both* scuffing methods.** It was applied in the integral method
  and in micropitting but not in the flash method, so the same gear was loaded two different
  ways depending on which criterion was running — 20 % low on this pair. Both parts now call
  one shared `HelicalLoadFactor`. When you touch one scuffing method, check the other.
- **Tooth root stress uses each gear's own face width**, capped at the mating width plus one
  module of overhang per end (ISO 6336-3). `min(b1, b2)` for both was conservative but wrong,
  and showed up as exactly b₂/b₁ on the wider wheel.
- **K_V defaulted to a hard-coded 1.10 while K_Hβ beside it was calculated.** Every result on
  the page used that stand-in unless the user opened the dialog; in the resonance range it is
  an order of magnitude low. Both default to *calculated* now, and `KvShown`/`KhbShown` return
  1.000 rather than 0 before the first run — a 0 in the box invites the user to "correct" it,
  which silently flips the field back to manual. **Test the page, not just the engine**: a
  harness that sets `UseDirectDynamicFactor = false` to compare against a standard will never
  see this class of bug.
- **The K_V dialog then opened with nothing in it.** Moving the deviation fields off the card
  and into the dialog kept the `@if (engine.UseMeasuredDeviations)` around them but dropped the
  checkbox that was the only thing ever setting that flag, so it stayed false for good and the
  whole of Method B's input was unreachable — the dialog showed its intro and its footer and no
  fields at all. The switch is now a *string-backed* select (`DeviationSource`), for the same
  reason `ToleranceSource` is one: `@bind` on a `<select>` goes through the value attribute, and
  the renderer drops that attribute when it is handed a bool `false`, so a bool-bound select
  cannot tell its two options apart. The class-derived values stay on screen `readonly`, the way
  the centre distance deviations do, so the dialog is never blank and you can see what the
  standard picked. **When a conditional block loses its condition's only writer, the block is
  dead** — check for one whenever inputs move between a card and a dialog.

**Five more, found in Aug 2026 against a real ISO 6336:2006 Method B report** (KISSsoft
03/2017; z 21/42, m_n 2, β 20°, a 68, x₁ 0,5, VG 220 at 70 °C). Tutorial 8 could never settle
these because its printed report is a DIN 3990 run — this one is the ISO run, and it closed the
~17 % on S_H that had been open for three rounds:

- **Z_β = 1/√(cos β), not √(cos β)** — ISO 6336-2 as corrected by **Corrigendum 1:2008**.
  √(cos β) is the DIN 3990-2 form; it is below 1, so it *credits* a helical pair instead of
  penalising it. This was the largest non-conservative error the flank side has had: 6 % on
  σ_H0 at β = 20°, 10 % at β = 25°. Three confirmations — the report prints the formula; its
  σ_H0 = 685,35 only reconstructs with 1,032 (the other factors give 664,29); and the same
  software's DIN run prints Z_β = 0,952 = √(cos 25°), i.e. it applies the two forms to the two
  standards exactly as the corrigendum implies.
- **Z_NT keeps descending past the 5×10⁷ knee**, to 0,85 at 10¹⁰ (exponent
  ln(1/0,85)/ln(200) = 0,030674). It was left flat at 1,0 as far as 10⁹. Both branches now
  reproduce the report to four figures: 1,008 at 4,5×10⁷ and 0,982 at 9,0×10⁷.
- **f_ma is the root sum of squares of the two gears' f_Hβ, not the larger** (Eq. 64). The
  deviations are independent. Anchor: f_Hβ 14 and 15 µm give f_ma = 20,51, which is what the
  report carries; max() would give 15.
- **Tip relief C_a was not an input at all.** Both scuffing services accepted `Ca1`/`Ca2` and
  the engine never supplied them, so every gear was rated as an unmodified profile. Now
  `TipRelief1/2`. Note the module *deliberately* keeps ISO/TR 13989-2 Clause 6.1.12, which only
  credits tip relief at ISO 1328-1 grade 6 or better — the reference software credits it
  regardless (X_Ca = 1,251 on a grade 8 pair). Fed grade 6 our X_Ca comes out 1,2508 against
  their 1,251, so the *equation* agrees and only the restriction differs; the results say so
  rather than silently ignoring an entered C_a.
- **Ra is its own input, not Rz/6.** The report calls out Rz 4,8 *and* Ra 0,60 — a ratio of 8.
  µ_m scales as Ra^0,25, so Rz/6 fed the flash temperature a 33 % high roughness.
  `FlankRoughnessRa1/2`, with Rz/6 as the fallback.

**What that leaves.** Fed the report's *own* ISO 1328-1:1995 deviations, our chain reproduces
it to K_Hβ 0,2 %, σ_H 0,4 %, S_H 0,6 % and S_F 2 %. Run with our own ISO 1328-1:2013 class 8
tolerances it lands S_H ~4 % low and S_F ~8 % low, because the 2013 class 8 is coarser than the
1995 grade 8 (f_Hβ 16/16 against 14/15). **That single edition mismatch is now the dominant
remaining difference on this module**, and it is conservative. Implementing the 1995 grades
alongside the 2013 classes is the next real accuracy step.

**The scuffing coefficient of friction, resolved.** µ_m ran ~1/0,85 high in both methods on
two unrelated gears. Two causes, both now fixed, and the size of each was recovered by solving
the reference reports' own printed numbers backwards:

- **ISO/TR 13989-1: X_R is the fourth root of the RUN-IN roughness**, 0,6 × the measured Ra. This said √Ra until
  Dec 2026, recovered from two reports that both had Ra = 0,60, where √0,60 and 0,36^0,25 are the same number
  (0,775). The printed standard settled it. √Ra was unsafe below Ra 0,6. **Two cases with the same input cannot
  tell two formulas apart.** Part 2 has its own expression, 2,2·(Ra/ρ_redC)^0,25.
- **K_Bγ multiplies w_Bt in the flash *temperature* but not in the *friction*.** Folding it into
  w_Bt wholesale — which is how it was first added — put it into both. The reports print the two
  separately for exactly this reason: "wBt 195,426" with "Kbg = 1,220, wBt*Kbg = 238,368"
  alongside. ISO/TR 13989-1 itself has no K_Bγ in the flash method; it is kept from the reports, on the safe side.
  Part 2 *does* use K_Bγ in its friction; the two parts genuinely differ, so do not
  "harmonise" them.
- Related: Part 2 is now fed the entered Ra, not Ra/0,6. The 1/0,6 scale-up assumed Part 2 wants
  the as-manufactured roughness while Part 1 wants the run-in one; the references feed one Ra to
  both and set X_E = 1,000, which is what X_E is for.

µ_m now lands +1,4 % and +5,2 % on the two reports, and that residual is the load, not the
friction: our w_Bt is 9 % and 29 % high because of K_Hβ (the ISO 1328 edition on one, the
favourable-contact-pattern Eq. (53) on the other), and µ ∝ w^0,2 accounts for it exactly.

**θ_S was never wrong.** It was recorded as "14 % low" — that was measured against Tutorial 8,
whose printed report is a DIN 3990 run. Against both ISO 6336 reports it lands within 0,2 %.
Do not compare a scuffing temperature across the two standards.

**What Tutorial 8's Figure 19 says now.** The ISO run it prints five numbers for — the one that
was ~17 % away for three rounds — is reproduced to S_H −1,8 % and S_F −3,8 %, conservative. Its
*scuffing* section still differs by design: it is DIN 3990-4, which has its own friction formula
and folds K_Bγ into the printed w_Bt, so our µ_m of 0,074 against its 0,111 is a standards
difference, not an error. Fixing Part 1 moved us toward the two ISO references and away from the
DIN one, which is the right direction for an ISO implementation.

**The Dec 2026 comparison with the printed ISO/TR 13989 and 15144** also found:

- **The load share before B and after D was too high** ((Q − 2)/15 + a third of the way, then a jump to 1). That was the
  mean flash temperature that ran ~21 % high.
- **X_Ca is 1 without a tip relief.** Eq. (32) of 13989-2 is a fit and gives 1,05 to 1,07 there, a credit for nothing.
- **Annex A of 13989 prints friction values that follow an older roughness factor**, not its own Eq. (7). `ScuffingTests`
  takes those values as given and checks the temperatures.

**The lubricant library** (`Services/LubricantLibrary.cs`). Ten named products, so the card asks
for a lubricant instead of six numbers. It is small on purpose:

- **Every field is copied from the manufacturer's published data sheet and cited per entry.**
  Viscosity, density and above all the FZG stages are properties of a *product*, not of a
  viscosity grade. Inventing a "typical" FZG stage would put a made-up number straight into a
  scuffing safety factor. Ten verified entries beat fifty plausible ones. **Where a value is not
  published it is `null`, the field stays editable, and the card says "not from this product".**
- **The FZG test variant is a trap.** ISO/TR 13989 Eq. (99) is calibrated to **A/8,3/90**
  (ISO 14635-1). Data sheets also quote **A/16,6/90**, and Klüber test their gear GREASES on the
  special low-speed rig **A/2,76/50**. All three are different tests and their stage numbers are
  not interchangeable. `FzgStageA8390` is only ever filled from a line that names A/8,3/90
  explicitly — Mobilgear's sheet prints two variants on separate lines, which is how the
  distinction became visible, and both Microlube greases publish only A/2,76/50 so they carry
  `null` while Klübersynth GE 46-1200, which does publish A/8,3/90, carries 12. Micropitting is
  FVA 54 / FZG GF-C, a fourth rig again.
- **The lubricant list is filtered by lubrication method** — greases when the mesh is
  grease-packed, oils otherwise — and the last pick on each side is remembered, so toggling
  oil → grease → oil does not silently change the user's viscosity grade. Names that shipped
  once must keep resolving: `Renamed` maps the old "… (grease)" spellings, because share links
  carry the name.
- **Resolve by name, never by index** — same rule as the material and bearing libraries, because
  share links carry the name.
- **A grease is a base oil plus a thickener.** `LubricationMethod.Grease` only sets X_S = 1,2;
  the base oil *type* and the base oil *viscosities* still apply and are still asked for. Grease
  + Mineral is a correct combination, not a contradiction — the KISSsoft tutorial's own gear runs
  on exactly that. NLGI consistency enters no equation here and is not stored.
- **Naming a default preset is not the same as loading it.** `ResetEngine` must call
  `OnLubricantChanged()`, or the card claims a product while the engine holds its own defaults.
  It shipped that way for one build: the summary read "Mobilgear 600 XP 220 … ν₁₀₀ = est." for an
  oil whose sheet publishes 19,0.
- In `ApplyShareState`, `OnLubricantChanged()` runs **before** the stored oil values are
  reapplied, so a link's own edits win over the preset.

**Scuffing — ISO/TR 13989-1, flash temperature method.** Θ_B(Γ) = Θ_M + Θ_fl(Γ), swept over
200 points on the path of contact. Three rules from getting it working:

- **X_M carries a factor of 1000 that is not in the printed formula.** Clause 3.2 says the
  units of B_M, c_γ and X_M "are adapted to the mixed application of metre and millimetre" —
  E_r is N/mm² while B_M is N/(mm^½·m^½·s^½·K). The anchor is Eq. (A.14): E = 206000, ν = 0.3,
  B_M = 435 must give X_M = 50.0. Without the 1000 the flash temperature comes out at 0.03 K
  instead of 27 K, which is how it was caught — a result three orders of magnitude out still
  produced a plausible-looking safety factor.
- **X_αβ comes from Part 2 Eq. (13), not from Part 1 Eq. (A.8).** Part 1 prints an abbreviated
  form that drops cos^0.25(α_n) and cos^0.5(α_t) and lands 1.6 % (spur) to 3.1 % (β = 20°)
  below its own Table A.1. Part 2's full expression reproduces both parts' tables to 5·10⁻⁴.
  This was found only by implementing the second method and comparing — which is the whole
  argument for carrying both.
- **Lubrication method reaches scuffing and nothing else.** ISO 6336-2's film factors Z_L, Z_v
  and Z_R see only viscosity, velocity and roughness; the method enters solely through X_S in
  Eq. (22), which sets the bulk temperature. The flash temperature itself is unchanged by it —
  there is a test for exactly that.
- **Judge scuffing on the margin in kelvin, not on S_B.** Clause 10.5 says a safety expressed
  as a quotient of temperatures "may cause confusion" and advises a demanded difference,
  "for instance ≥ 50 K". The results colour the row on the margin.
- The oil temperature is either entered or built as ambient + rise, with the rise supplied by
  the user. This module does not model a thermal network and must not pretend to.

**Micropitting — ISO/TR 15144-1, Method B.** A lubrication-regime failure, so the criterion
is a ratio of lengths: λ_GF,Y = h_Y/Ra, evaluated at the seven points A, AB, B, C, D, DE, E
and minimised. Three things worth knowing:

- **The flash temperature is exactly zero at the pitch point C**, because the contact rolls
  without sliding there. That falls out of the equations rather than being imposed, so it is
  the cheapest sanity check on the whole sweep — if C is not zero, the tangential velocities
  are wrong.
- **λ_GFP is calculated from the load stage** (Dec 2026) with the test gear of ISO/TR 15144-2; it used to be read off
  a digitised figure. `MicropittingTests` holds that report's four worked examples. Without a test result the stage is
  5, the lowest, as the standard asks; a product that publishes none must not keep the previous product's.
- **The levers are roughness and viscosity, not strength.** Halving Rz roughly doubles λ. The material enters only
  through W_W, by its heat treatment: a nitrided gear needs 1,5 times the film.

**Agreed for the next change to this module** (Aug 2026) — **both done Dec 2026**, see "The
Dec 2026 maintenance round". Kept for the reasoning:

- **Helix hand was not an input.** It reaches no ISO 6336 equation, which is why it was never
  asked for — but the 3D viewer needs it and the reference reports print it (`Hand of gear:
  right / left`). Add a select under the helix angle for GEAR 1 only; on an external pair gear 2
  is necessarily the opposite hand, so it is derived. Hide it at β = 0. It has to reach both the
  share state and `Build3dParameters()`, or a shared link draws a mirrored model. Check what the
  viewer currently assumes before wiring it.
- **The oil temperature defaults to the estimated route.** `OilTemperatureFromAmbient` is `true`,
  so a new calculation runs on ambient + a 50 K rise rather than on a stated θ_oil. That is the
  same class of problem the K_V default was: a stand-in reaching the results without being asked
  for. ISO/TR 13989 wants θ_oil itself, and commercial software asks only for it (its root and
  flank temperature fields belong to dry-run and plastic gears, which this module does not
  cover). Flip the default to "entered directly" and keep ambient + rise as the opt-in estimate.

**Two deliberate conservatisms are named in the results card**, because a visitor comparing
against commercial software otherwise reads them as errors:

- **K_Hβ stays on the additive Eq. (52) with B₁ = B₂ = 1.** Commercial packages apply Eq. (53)
  and B = 0,7 once told the helix carries end relief and the contact pattern is favourable. On
  the 22/45 benchmark that is ~9 % on K_Hβ and ~6 % on S_H. Note the *floor* is what actually
  governs on their side: their F_βx of 4,50 µm is Eq. (55)'s max(0,005·F_m/b; 0,5·f_Hβ), not the
  4,39 µm the compensating form gives. Our engine computes the same 4,50 floor — it simply never
  binds, because the additive branch sits far above it.
- **σ_Flim comes from ISO 6336-5:2016**, i.e. 425 MPa for case-hardened MQ. The 2006 edition
  gives 430, worth ~1,2 % on S_F. Both are defensible; the newer table is the one implemented.

**Out of scope, stated in the results card:** tooth flank fracture. Planetary gears are the
`planetary-gear` module. Internal pairs are the `internal-gear` module — see the next section. Within micropitting: the profile-modified load sharing branches, and ε_α > 2 which the standard restricts to Method A. Within scuffing: bevel/hypoid geometry and the profile-modified load sharing
branches (Clauses 9.3, 9.5, 9.7) are not implemented — a stated tip relief still reaches the
approach factor.

### **Browser tests — `Tests/browser/` (24 Dec 2026)**

`node Tests/browser/run.mjs publish/wwwroot [test ...]` uses the PUBLISHED site in headless Chrome;
the deploy workflow runs it before the upload, so a page that breaks there does not go live. Per
calculator: the refusal of an empty form, the worked example typed in, the results, the PDF, the 3D
view, the shared link opened in a second tab with identical results, duplicate ids, fields without a
name, a 375 px phone, console errors, and every outside host contacted before consent.

- **A new calculator needs an entry in `calculators.mjs`**; the `home` test fails without one.
  Renaming a label changes its field's id, and the entry has to follow.
- No npm package: `chrome.mjs` talks to the installed Chrome directly. Node 22 or later.
- It needs the static pages too, so run `tools/generate-static-pages.mjs` first. `dotnet run` cannot
  stand in: it answers every address and hides a broken deep link.
- **Read a PDF stream by its `/Length`, never up to the line break before `endstream`.** The last byte can
  be a line break itself, and it depends on the build stamp: one deploy failed on it at random.
- A failed test runs once more, because jsPDF and three.js come from cdnjs. Passing only then is
  reported as a warning.
- Not covered: signing in, saving to an account, and analytics after Accept.

### **Internal Gear Pair — `/internal-gear` (Oct 2026)**

An external pinion in an annulus. **It is not a second engine and not a second page.**
`Pages/InternalGearPair.razor` is three lines that render `<GearPair Internal="true" />`, and
`GearPairEngine.InternalGear` switches each standard onto its internal branch. A copy of a
4000-line page and a 2200-line engine would have drifted from the originals the first time
either changed — keep it that way, and key every difference off `Internal` / `InternalGear`.

**`IsVerified = false`.** No reference report for an internal pair has been run. The user has
one to supply; when it arrives, diff it the way the external reports were and promote the flag
only then. Until that run, these are assumptions rather than anchors:

- **K_V:** the annulus as infinite mass in Eq. (30) (m_red = m*_1). ISO 6336-1 6.4.7.4 a) says this for a ring fixed to
  the housing; for a ring that turns it is an assumption. zn2 → ∞ in Eq. (82) is no longer one: 9.3.1.5 b) says so.
- **ISO 6336-3 Eq. (11), ρ_fPv for internal gears, is not implemented** — ρ_fP is used as entered, because the
  equation needs the pinion cutter. Leaving it out makes the root stress of the annulus 2,5 to 26 % too high in
  the cases tried, most with a small cutter, so it is safe. Everything else in the internal tooth form *is*
  anchored (below), and its geometry agrees with the SDP/SI handbook (`GearHandbookTests`).
- **Z_D = 1** for the annulus.

**Sign convention — the main footgun.** Every input and every reported diameter stays a
**positive magnitude** (z2, a, d2, d_a2, d_f2), because that is what a drawing states. The
standards write the internal case with z2, a, d2… and u **negative**. `GearPairEngine.Sign2`
(+1/−1) applies the sign locally where an equation needs it. The services take one of two
routes, and which is which matters:

- `Iso6336ToothForm.Calculate` takes the internal gear's **signed** z, d and d_a (z < 0 is
  what selects the internal branch) — the standard's equations are written that way and the
  code mirrors them line for line.
- Everything else (`Iso6336DynamicFactor`, `Iso6336SurfaceFactors`, `GearToothMeasurement`,
  both scuffing services, micropitting) takes **magnitudes plus an `InternalGear` / `Internal`
  flag** and signs internally. The external path through each is numerically unchanged (the 41
  pre-existing tests and the gear-pair worked example still reproduce).

**x2 on an annulus** keeps ISO 21771's meaning: positive moves the profile towards the tooth
TIP, i.e. towards the axis — thicker tooth, *smaller* |d_a2| and |d_f2|. A larger centre
distance than a_d gives a **negative** Σx.

**What is anchored, in `Tests/InternalGearTests.cs`:**

- **Internal tooth form** (60° tangent, Eq. 13/14/16/17/19 in the signed form) against an
  independent vector derivation — trochoid of the rack's tip-fillet centre, offset by ρ_fP,
  tangent at 60°, load on the involute normal at the outer point of single contact. The same
  derivation, run for an external gear, reproduces the existing closed form exactly, which is
  what makes it a fair judge of the internal branch. Agreement is 1e-12.
- **Tip (trochoid) interference** — the Colbourne condition
  G_s = z1(inv α_a1 + δ1) + (z2−z1) inv α_wt − z2(inv α_a2 + δ2) ≥ 0 — against a brute-force
  simulation that sweeps the pinion outline through the annulus frame: both switch at
  z2 − z1 = 9 for z1 = 40 unshifted 20°. **Do not "simplify" it to a z2 − z1 rule of thumb.**
- **Root interference, d_Nf ≥ d_Ff at both ends of the path.** The annulus tip must meet the
  pinion at or above the pinion's root form circle, and the pinion tip must leave the annulus
  inside the annulus's form circle (rack-generated, nominal x — the conservative side). The
  ISO 21771 d_Ff is anchored to a brute-force rack generation (d ≈ 28.211 for z 20, m_n 1.5,
  ρ* 0.3). **The first version compared ρ_1A with the base circle only, passed a pair whose
  annulus tip ran 0.12 mm down the pinion fillet, and shipped it as the page default** — caught
  in the pre-publish review, Oct 2026. Do not go back to the base circle.
- **Dimension between balls**: the ball centre computed from the signed involute relation is
  checked by brute force to sit D_M/2 from the annulus flank. On an annulus a thinner tooth
  moves the balls OUT, so both permitted M_i limits are *above* nominal — and the LARGEST
  permitted M_i belongs to A_sni. `ResolveAllowancesFromMeasurement` swaps the two limits for
  the annulus and the results table labels them accordingly; both were the external way round
  in the first version.
- **Backlash**: a larger centre distance *closes* an internal mesh, so the minimum backlash
  uses the UPPER centre distance deviation (`CentreDeviationForMinBacklash`).
- **Directions**: σ_H0 carries √((u−1)/u); the internal pair runs cooler (flash temperature,
  integral temperature, H_V) than the external pair of the same teeth; ρ along the path
  grows from A to E on both flanks; flash temperature is zero at C.
- **The internal X_G** of ISO/TR 13989-1 (Eq. A.6 with u negative; Eq. A.7 was not to hand)
  agrees with the general Eq. (5) to the same ~2,5 % it does on an external pair.

**The default pair (z 24/60, a 27.6, x1 +0.2 → x2 ≈ −0.63, ISO 53 profile A) is chosen, not
decorative.** THREE constraints pull against each other on every internal pair here:

- with near-zero x2 the annulus tip lands on the pinion fillet (d_Nf1 < d_Ff1) — unshifted at
  a_d the default teeth miss by 0.13 mm — so the centre distance has to open up;
- but a larger centre distance on an internal pair makes Σx MORE NEGATIVE, and ISO 6336-1
  Eq. (82) — c′, so c_γ, K_V, K_Hβ and K_Hα — is valid only down to Σx = −0.5;
- in the rack-generated model ISO 6336-3 rates the annulus root with, a negative x2 shrinks the
  annulus fillet radius (signed Eq. 17), and with profile B (ρ* 0.30) every clean pair found had
  q_s near or past the 8 that Eq. (36) is valid to. `Negative_annulus_shift_shrinks_the_rack_model_fillet`
  pins this.

**The previous default, a 27.8 / x1 +0.1, broke the second one** (Σx = −0.588) and opened on a
green "meets ISO 6336" verdict directly under its own Eq. (82) warning — the Nov 2026 gear
report's D-03. A sweep of a (0.05 mm steps) and x1 (0.1) found the clean window narrow, roughly
a = 27.45 to 27.65 for these teeth; the new pair has d_Nf1 − d_Ff1 = 0.057 mm, Σx = −0.431 and
q_s2 = 6.48, and `GearValidityTests` pins it inside every limit.

The real-world remedy is an enlarged annulus tip diameter rather than a profile shift, which
leaves the annulus root alone. **The module cannot express that yet** — d_a2 always follows
from x2 and k. Adding a direct d_a2 input is the next change worth making, and it is the most
likely place a reference report will disagree. ISO 6336-3 Eq. (11) (ρ_fPv, not implemented) is
the second.

**Validation:** the page refuses a centre distance below a_d·cos α_t (no α_wt exists; the
engine would clamp it to 0° and return an infinite Z_H). That applies to the external page too.

**The 3D viewer has its own builder here (`internal-gear`, Jan 2027).** Not on the internal page, deliberately: W_k and the chordal caliper on
the annulus (no instrument reaches its flank; the cells show "—" and the W_k tolerance route
is not offered), and the undercut limit of the annulus. Not checked: cutter interference when
shaping the annulus, and radial assembly of the pinion — the cutter is not an input.

**Verifying a change:** `Tests/Mekanika.Tests.csproj` (xUnit, `dotnet test`), run by the
deploy workflow before Publish. The gear anchors live there as tests rather than as prose:
inverse-involute round trip, W_k for m=1 z=20 20° = 7.6604 mm, Z_H = 2.494573 against its
closed form, Z_E = 189.8, ε_α = 1.6352 by hand, the life-factor curve ends, and that K_V and
K_Hβ are calculated rather than the stand-in 1.10 they once defaulted to. That anchor set is
how the Y_ε bug was found; a plausible-looking safety factor will not reveal it.

**An anchor proves the curve is evaluated right, not that it is the right curve.** Z_NT
passed its own anchor for as long as it was on the wrong row of ISO 6336-2 Table 2. Where a
test can check direction as well as a point — monotonic life factors, a rougher root never
scoring better, doubling the power never raising a safety factor — it does, because that is
the part a single point cannot see.

### **Disc Spring — `/disc-spring` (Nov 2026)**

Disc springs (Tellerfedern, Belleville washers) to **DIN 2092**, with the thickness groups, the
series ratios and the permissible stresses of **DIN 2093:2006-03** (in `references/disc-spring/`;
DIN 2092 itself has not been to hand). `Services/DiscSpringEngine.cs` + `Pages/DiscSpring.razor`
+ `Tests/DiscSpringTests.cs` + `wwwroot/content/disc-spring.html`.

**The Dec 2026 round, against DIN 2093 and SPIROL's design guide:**

- **σ_III and σ_IV had the wrong sign on the (K₂ − 2K₃) term**, so σ_III came out up to 4 times too
  small on series C and point II was named as governing where III does. The identity
  σ_III − σ_IV = (σ_II − σ_I)/δ holds with either sign, because the term cancels in the
  difference. **An identity only checks what does not cancel in it.** With the sign corrected, all 54
  discs of the DIN 2093 tables agree; `StressesMatchThePublishedTables` keeps some of them.
- **The static limit is 1600 MPa on σ_OM** (§11.1), at the largest deflection, for spring steel only.
  The 2600 MPa on σ_I that stood here is not in the standard. σ_OM = −(3/π)·c·K₄, checked
  against the tables. Another material has no limit until the user enters one, and the page then
  says "no limit known" rather than passing or failing it.
- **h₀ is l₀ − t, also with contact surfaces.** The equations use h₀' = l₀ − t' (`ConeHeight`),
  but 0,75 h₀ and 0,15 h₀ count from `NominalConeHeight`; the DIN 2093 tables show it. Mixing them allowed
  19 % too much travel on the 140 × 72 × 8 disc.
- **Fatigue comes from Figures 5 to 7 as straight-line fits** (`FatigueLine`), at or just below the
  printed lines, for 10⁵, 5·10⁵ and 2·10⁶ cycles and no other number. Figure 6's horizontal axis is
  drawn out of scale (its σ_U diagonal reads 1042 at 1000), so it shares the slope of Figure 5.
  The standard's conditions are checked in `FindFatigueNotes`: spring steel, t ≤ 14, no discs in
  parallel, at most 10 in series, s₁ ≥ 0,15 h₀. Outside them there is no figure and the reason is shown.
- **The safety is allowed range / actual range**, as on the helical springs, and both tensile points are
  held against the line; the weaker governs.
- **Old links carry `szul` (2600, for σ_I). It is not read.** The own σ_OM limit is `somzul`, 0 = the
  standard's.
- 1,25 mm is thickness group 2, not 1.
- **A blank t' is 0,94 t for series A and B, 0,96 t for series C** (DIN 2093, note a under its
  tables). The dividing line h₀/t = 0,95 is ours, halfway between the thick discs of tables B and C
  (`ReducedThicknessRatio`). The force at 0,75 h₀ is the same for every t'; the stresses and the
  force near flat are not. The series (`SeriesFor`) is judged on h₀/t with h₀ = l₀ − t, not on h₀'.

**`IsVerified = false`**: DIN 2092 has not been read, and the fatigue lines are fits. Besides the
published values above, it rests on these identities:

- **K₄ = 1 exactly when t' = t, for any l₀/t.** Substituting t' = t collapses DIN 2092's C₁ to
  1/u and C₂ to 1 + 1/u with u = 5/32 (l₀/t − 1)², and then
  K₄² = −1/(2u) + √((1/(2u) + 1)²) = 1 identically. A mistyped coefficient in either C breaks
  it. This is what makes the contact-surface branch trustworthy with no worked example.
- **The rate is the derivative of the force and the energy is its integral**, both checked
  numerically. The energy integral collapses to a square, which is a second check on the force.
- **σ_III − σ_IV = (σ_II − σ_I)/δ**, identically, at any deflection. This is the whole content
  of the Almen-Laszlo −z/r stress field: the part of the stress that flips sign between the two
  faces is the same at both radii apart from the 1/r. It catches a slip on the 1/δ or on K₃, and
  not one on the common term (see above).
- **The tangent rate at flat is exactly zero when K₄·h₀/t' = √2.** The rate is proportional to
  K₄²(a² − 3ax + 1.5x²) + 1; its minimum over the travel sits at x = a and equals 1 − 0.5K₄²a².
  So snap-through is a property of the shape alone — no load, material or diameter enters it —
  and series C's 1.30 is deliberately just inside it.

**What is NOT implemented, and why each is a decision rather than an omission:**

- **Relaxation.** DIN 2093 has diagrams of force loss over σ_OM (Figures 3 and 4); they are not
  used, and the page only says that a higher σ_OM loses more.
- **The DIN 2093 size tables.** Dimensions are entered freely. The series shown is a
  *resemblance test* on h₀/t (A ≈ 0.40, B ≈ 0.75, C ≈ 1.30), which is derived rather than
  reproduced — see the note on quoting standards above. The standard is to hand now; whether its
  table may be embedded is the user's decision, not a technical question.
- **Friction, setting/relaxation and temperature.** All three push the same way on a stack that
  is worked hard, and all three are named on the results card.

**Three things that bit, all found by reading the live page rather than by a test:**

- **The static check is reported TWICE and must be.** `SafetyFactorAtPosition2` judges the design;
  `SafetyFactorStatic` is the "may it ever be compressed flat" question, and its status reads
  "needs a stop" rather than FAIL unless s₂ actually reaches flat. One number cannot say both things.
- **The travel comparisons need a tolerance, and so does the page's own.** The interesting
  deflection *is* the limit: 0.675 typed into the field differs from a computed 0.75 × 0.9 in
  the last bit of a double. The engine's warning got a tolerance; the page's
  `TravelMargin < 0` branch did not, and printed "Travel Margin −0.000 mm" under a verdict
  reading "s₂ is 0.000 mm beyond the limit". Both carry one now.
- **The first Group 3 test fixture was a disc that cannot exist** — 80 × 40.5 × 8 has De/t = 10
  and runs to 7786 MPa at flat. Every K₄ assertion passed on it regardless, and it had already
  reached the content file as the worked contact-surface example. Replaced by 140 × 72 × 8
  (De/t 17.5). **A fixture that satisfies the property under test can still be nonsense**; check
  it against the module's own shape guidance too.

**Stacks are ideal.** n in parallel multiplies force, i in series multiplies travel, and the
free length gains the *material* thickness t per extra parallel disc — not t', which describes
the ground contact flat rather than how thick the disc is. Friction between nested discs is
called out on the card as unmodelled and optimistic for the loading branch.

**The module carries a 3D viewer** (Nov 2026) — `BUILDERS['disc-spring']` draws the real
column, `i` sets of `n` discs with the sets alternating, at the working deflection, with free
and flat on the state button. The construction and what it does and does not represent are in
the "3D Geometry Viewer" section above; the one thing to know here is that the drawn column
length is tied to l₀, `StackFreeLength`, `Position2.StackLength` and `StackSolidLength`, so a
change to any of those shows up in the geometry rather than quietly disagreeing with it.

### **Limits and Fits — `/limits-fits` (Nov 2026)**

ISO 286-1:2010 in full: every tolerance class A–ZC / a–zc, IT01–IT18, nominal sizes above 0 up
to 3150 mm, and the fit two classes make. `Services/Iso286.cs` (tables + the 4.3 reading rules),
`Services/LimitsFitsEngine.cs` (the fit, Figures 10–13), `Pages/LimitsFits.razor`,
`Tests/Iso286Tests.cs`, `wwwroot/content/limits-fits.html`. First module of the new
**Tolerances** nav category, which the tolerance stack-up joined in Dec 2026. It was built first
*because* the stack-up needs it: a stack contributor should be enterable as "Ø25 H7". (Whether
any free stack-up tool already does that has not been checked; none was opened and tried.)

**`IsVerified = true`, and why that is defensible here when it is not elsewhere:** the engine is
the standard's own tables and rules, not a model, and `Iso286Tests` reproduces every worked
example ISO 286-1 prints to the micrometre — 90 F7/f7, 28 P9, 20 K7, 40 U6, 60 M6, and the
three Annex B fits at 36 mm with their clearances and spans.

**The tables are generated, never hand-edited.** `tools/iso286/` extracts them from the PDF by
word coordinates and regenerates the C# block; its README says how, and running it reproduces
the block in `Iso286.cs` verbatim. The gate is `assemble.py`, which exits non-zero and writes
nothing unless its cross-checks give exactly the one known disagreement: the 241 values the old partial `Iso286.cs` carried (all reproduced), 1107 hole/shaft
mirror pairs, and that the "+ Δ" marks in K, M, N sit exactly above 3 up to 500 mm.

**Three things in the standard that are not "read the cell":**
- **ef above 18 up to 30 mm is −28, not the printed −25.** The mirror check found exactly one
  disagreement in 1107: Table 4 ef −25 against Table 2 EF +28. cd/ef/fg lie near the geometric
  mean of their neighbours — √(40·20) = 28,3 — though not exactly (34 for 34,6; 70 for 68,9), and
  in every other range the two tables agree. `gen_cs.py` asserts the printed −25 before correcting it, so a fixed source
  stops the generator rather than double-correcting. The page shows a note when ef hits it.
- **M6 above 250 up to 315 mm is ES = −9 µm** (Table 2, footnote b). The footnote says "instead
  of −11", and −20 + Δ(IT6) = −20 + 9 = −11 is exactly what the Δ rule gives there — a free
  check on both tables. Δ is reported as 0 for that case, because ES is the footnote's value
  outright; showing "Δ +11" would reconcile the numbers and misstate Δ.
- **Δ is only for IT3–IT8** ("only relevant for … IT3 to IT7/IT8", 4.1). The table is 0 up to
  3 mm and stops at 500 mm. K above IT8 exists only up to 3 mm and N above IT8 not above 500 mm
  — both cells are empty, not dashed, and the engine refuses them by name rather than reading 0.

**The PDF has two layout traps, and each produced plausible wrong numbers first:**
- Table 3 is printed **rotated 90°** over two pages, with `−1 000` split across two lines.
- Its P column above 250 mm is set against the **first** row of each merged group, not centred,
  so P for 280–315, 355–400 and 450–500 came out empty. A targeted `first_row_fill` for P alone
  fixes it, and the mirror check (P = −p) confirms it.
- In Table 4 a first attempt let merged cells span any run of rows, matched six-row "spans"
  that do not exist, and put `a = −290` across 3–30 mm. Merged cells are now constrained to one
  whole main range of Table 1, which is what the standard's layout actually does.

**js is the one deliberate inconsistency, and it is an open decision.** `Iso286.TryResolve`
(the page) gives ±IT/2 exactly, as ISO 286-1 defines. `Iso286.TryGetDeviations` (what
interference-fit and gear-pair call) keeps its old ±(IT−1)/2 for any odd whole IT. ISO 286-2 is
believed to permit that rounding for JS7–JS11 only; gear-pair offers js6–js10 for the centre
distance and is benchmarked, so changing js6 there moves its results by 0,5 µm. Not changed
without the user, and not without ISO 286-2's wording (`references/README.md`).

**`TryGetDeviations` now answers far more than it used to** — every class, up to 3150 mm,
where it once covered h, n–u, H and js at IT5–IT11 up to 500 mm. The interference fit and the
gear pair therefore resolve classes and sizes they used to refuse. Every value the old lookup
returned is unchanged: old and new were compiled side by side and compared over every class and
grade at 0.5 mm steps to 520 mm (83 664 values, 0 different, 0 lost). The unit test
`Legacy_lookup_matches_the_full_tables_everywhere_else` does NOT show that; it compares the new
code with itself. **Two consequences outside this module:** a gear pair above a = 500 mm used to
fall back to an assumed ±30 µm and now gets its real field, so its backlash moves; and
`InterferenceFit.razor` (two messages) and `GearPairEngine` (one) said the table stopped at
500 mm. Corrected Dec 2026: an unresolved field now quotes `Iso286.TryResolve`'s own reason —
"t6 is not defined by ISO 286-1 for nominal sizes above 18 up to 24 mm" — because with the full
tables in place a refusal means the STANDARD leaves the cell empty, not that the site's table
is short.

**The preferable fits are read from the figure, not remembered.** Figures 10–13 frame the first
choices, and a frame does not survive text extraction; they were read off the rendered page.
A fit is "first choice" when its basic part is bold and its mate is framed, so H10/d9 and h8/E9
are listed but not starred — H10 and h8 themselves are not first choices.

**Two Razor traps hit this page, and both are silent:**
- **`Ø@Mm(x)` renders literally.** A `@` preceded by a letter is taken for an e-mail address and
  not evaluated — the page printed "Fit Ø@Mm(engine.NominalSize)". Write `@($"Ø{Mm(x)}")`.
  The same goes for `IT@grade`. A text scan for `\w@[A-Za-z(]` finds them.
- **An SVG `<text>` straight after C# statements is Razor's own `<text>` tag** (RZ1023). Wrap
  the loop body in a `<g>`.

**No safety factor, so no `GetSafetyRowClass`.** The module is a lookup: the result is a pair
of limits and the fit they make, judged by type (clearance / transition / interference) and by
whether it is a preferable fit. The verdict alert follows the type. Do not invent a safety
factor to fill the template.

### **Tolerance Stack-Up — `/tolerance-stack-up` (Dec 2026)**

A one-dimensional chain of 2–30 contributors, worst case and statistical, at the assembly
temperature and at the lowest and highest operating temperature. `Services/ToleranceStackEngine.cs`,
`Services/Iso2768.cs` (Table 1 of ISO 2768-1:1989), `Services/ToleranceStackShare.cs`,
`Pages/ToleranceStackUp.razor`, `Tests/ToleranceStackTests.cs`,
`wwwroot/content/tolerance-stack-up.html`. Second row of the **Tolerances** nav category.
ISO 286 classes come from `Iso286.TryResolve`, the same call the limits-and-fits page makes.

**`IsVerified = false`.** No reference report has been run. What it rests on: identities (RSS
against the closed form, full shift = worst case, mirrored directions, shares summing to 1), a one-million-sample
simulation, an ISO 286 fit entered as a two-link chain (36 H8/f7 gives the standard's own 25 and
89 µm), and hand-calculated expansion.

**The statistical range is the estimated-mean-shift model**, `m·Σ|a|t + 3·√Σ((1−m)|a|σ)²`,
capped at the worst case. At m = 0 and Cp 1,00 it is plain RSS; at m = 100 % it is the worst case.
The cap is needed: two uniform contributors have 3σ = 2,45 t against a possible 2 t.

- **The rate outside the requirement is a normal approximation**, taken on the worse side of the
  shifted mean. Bounded distributions that cannot leave the requirement report 0. The page says to
  read its order of magnitude only.
- **The verdict covers all temperature states at once**, and a nominal correction is computed over
  the same window: a chain centred cold can fail hot.
- **Expansion applies to the size including its deviation**, from the 20 °C reference, so the
  assembly state moves as well when assembly is not at 20 °C.
- **ISO 2768-1's table was checked cell by cell** against the identical Indian adoption
  (IS 2102-1:1993, public). Class c above 3 up to 6 mm is ±0,3; a search summary said 0,2. A new
  edition of ISO 2768 is being published and has **not** been compared — see `references/README.md`.

**A page that REPLACES its engine on restore must leave the results view first.** Every other
`ApplyShareState` writes into the existing engine; this one assigns a new one, and `Calculate()`
renders once (the spinner) before it validates. With results already on screen, that render read
`States[0]` of an engine that had none and took the page down — for a valid link as well as a
damaged one. `showResults = false` comes before the assignment. Only opening a second link over
visible results shows it; a first load never does.

**Chart captions are `<div>`, not `<p>`.** The PDF walker prints paragraphs and does not draw
inline SVG, so a caption written as `<p>` lands in the report describing a chart that is not there.
(`LimitsFits.razor` still has one.)

**Not modelled, and said on the page:** 2D/3D chains, form and tilt unless entered as rows,
correlated parts, forces once the gap closes, and temperature gradients.

### **O-Ring Groove — `/o-ring` (Dec 2026)**

Piston, rod and face seals: squeeze, stretch, gland fill, extrusion and an estimated force, at
20 °C and optionally cold and hot. `Services/ORingEngine.cs`, `Services/ORingSizes.cs` (AS568),
`Services/ORingShare.cs`, `Pages/ORing.razor`, `Tests/ORingTests.cs`, `wwwroot/content/o-ring.html`.
Under **General** in the menu, at the user's request; a Seals category for one module was dropped.

**`IsVerified = false`.** The limits are those of ISO 3601-2:2008 (DIN ISO 3601-2:2010, in
`references/o-ring/`). A 2016 edition replaced it and a newer one seems to exist; neither was to hand.
Two glands were also compared with a seal manufacturer's calculator: the rod agrees to the last digit it
prints, the piston to about 0,1 point.

- **The squeeze limits (Figure 8) are for CENTRED parts, and only the centred squeeze is judged by
  them.** Measured: the 784 glands of the standard's Tables 2 and 4 keep the limits centred, with few
  exceptions to about a point, and far more break them off-centre. (Its own pneumatic piston
  glands above 5 mm section exceed its Figure 8 either way.) Off-centre, 0,2 mm must be left. Do not go back to judging the off-centre
  squeeze by the percentage; that would call the standard's own glands faulty.
- **Everything is a range from the tolerances**, never narrower than what real parts give, which a
  brute-force test over all limit sizes checks.
- **The limits depend on cross-section, motion, and liquid or gas**, with straight lines between the
  five sections. Stretch on a piston: 2 to 8 % static, 2 to 5 % moving. A rod ring must not be smaller
  than its groove. FFKM and the fit of a face seal are manufacturers' values.
- **One `Check()` call gives the table row and the sentence in the verdict**, so they cannot disagree.
  A finding without a number of its own uses `Warn()`.
- **Annex B.2 contradicts itself**: the groove is 114,46 mm in two steps and 114,66 in the last. Only the
  first gives the squeeze it prints.
- **`Iso286.Limits` is in µm**, `ORingDimension` in mm.
- **Swelling counts only where it hurts**: the ring may be swollen or not yet, whichever is worse.
- **The size table** agrees with ISO 3601-1 in all 346 sizes. Millimetres are rounded half up in
  `decimal`: `Math.Round` on a double made 56 of them 0,01 mm too small. Class B is a formula; class A is
  the list's, or Table A.2 for other sizes.
- **Extrusion limits were read off a published chart**, rounded down, for up to 71 °C. A back-up ring
  switches the check off, because the bare ring's limits then say nothing.
- **`Suggest()` may end outside a range**, because AS568 comes in steps; the page then says what is open.
  The standard says the same of round metric bores. It searches ring and depth together, starts from the
  standard's groove width, and refuses a cross-section with no ring near the diameter.
- Not covered: dovetail grooves, rotation, vacuum, compression set, growth of the bore under pressure.

### **Stepped Shaft — `/shaft` (Dec 2026)**

A shaft of 1–12 cylindrical segments on two or three bearings, loads in two planes: reactions, moment and
torque diagrams, deflection, slope, twist, first critical speed, and the static and fatigue safety
of every shoulder, keyway and groove. `Services/ShaftEngine.cs` (statics, beam, sections, verdict
findings), `Services/ShaftFatigue.cs` (every Shigley factor), `Services/ShaftShare.cs`,
`Pages/Shaft.razor`, `Tests/ShaftTests.cs`, `wwwroot/content/shaft.html`. First row of Shaft & Hub.

**Shigley, and only Shigley.** The user chose it over DIN 743 because Parts 2 and 3 of DIN 743 were
not to hand. The two split the same influences differently (DIN puts surface and size into K_σ,
Shigley into S_e), so **never bring a single factor across**. The page says it is not DIN 743.

**`IsVerified = false`**: no reference report. What it rests on instead, all in `ShaftTests`:

- Shigley Ex. 7-2/7-3, rebuilt from Figure 7-10: reactions and moments to 0,2 %, slopes and
  deflections of Table 7-3 within 1 %. The table is bending alone, so the test takes the shear part
  off first; the page's larger deflection is not an error. **D2 ends at the ring groove E
  (1.75 in), not at F (2.0)**; reading it as F put the slope at A 1,3 % out and looked like an engine error.
- Ex. 7-1's four criteria, and Ex. 7-5's critical speed between Dunkerley and Rayleigh.
- Closed forms (central load, overhang, end couple, own weight, first critical speed), each with its
  shear term, and M = EI·θ′ at every element. A short stepped hollow shaft is also integrated
  directly from its moment line and compared at every node.

**The beam is Timoshenko: bending and shear.** Shear is 2,2·(d/L)² of the bending for a central load,
so 9 % at L = 5 d and 24 % at L = 3 d. The coefficient is Cowper's for a round section with a bore;
the hollow form was re-derived from the annulus flexure function, because no source for it was to
hand. **The slope reported is the turn of the section, θ, not v′**: a bearing ring follows θ. The mass
matrix is translation only on purpose, since the gyroscopic effect of a turning shaft outweighs the
rotary inertia and leaving out both is the safe side; adding rotary inertia alone would be wrong.

**Constants that differ between editions of the book.** The surface factor is the 11th edition's
fit; the 8th to 10th carry an older one (machined 4,51 / −0,265 against 3,04 / −0,217), and the
book's worked examples use the old one, so our S_e is a few per cent below theirs. The Neuber
constant is printed in kpsi and √in and converted in one place. Every constant was read from a
published source; add none from memory.

**Fillet factors are Pilkey's equations for Peterson's charts**, in three ranges of h/r. Two limits
are handled in code: h/r is capped at 20 (then the finding "outside the range" goes amber), and the
torsion equation, stated to h/r = 4, is used on to 20. Against Shigley's Table 7-1 that gives 2,4
for 2,2, so it errs safe, and the page says so per shoulder.

**The bore belongs to the segment** (`ShaftSegment.Bore`, 0 = solid); there is no bore of the whole shaft.
At a step `LargerBoreAt` goes with `SmallerDiameterAt`. An old link's `bore` is given to every segment. The
corner where the bore changes has no stress concentration of its own, and a remark says so.
**A bore must reach one end of the shaft** (Dec 2026, the user's find): `BoreProblem(i)` refuses one with solid
segments on both sides, and the form says so while typing. One wider than the way in is only a remark.

**A hole across the shaft is a notch, `ShaftNotchType.TransverseHole`** (Dec 2026). `ShaftFatigue.TransverseHole`
holds own fits to Shigley's Table A-16 (the publisher's appendix A is public); the table itself is not in the
repo, a few cells are test anchors. Against K/A of the table: −1 to +4 % in bending, −5 to +12 % in torsion.

- The nominal stress is that of the section WITH the hole (`BendingShare`, `TorsionShare`), as in the table.
- **K_ts in the table is the peak SHEAR stress, and the edge of a hole is free**: the stress there is a
  tension of twice that. √3·K_ts·τ would be 13 % too low, so K_ts is raised by 2/√3 (`HoleEdgeInTorsion`).
  The book does not do this, so the page comes out below it.
- Axial force has no table: K_t 3 on the area left. Below a/D = 0,05 the values run to 3 and 2; above 0,3, or
  with a bore above 0,9 D, `Validate` refuses.
- Not modelled: the hole's effect on stiffness and weight, a tight pin, holes that meet. A hole near another
  notch gives a remark.

**Gears, pulleys and couplings are rows of the same `Loads` list**, told apart by `ShaftLoad.Kind`.
`ShaftEngine.Resolve` turns each into a plain Force row, `Calculate` works on those (`acting`), and
nothing after that knows the kinds. A new element is a case in `Resolve`, `ElementForces`,
`ElementProblems` and the page; the numeric fields go into `ShaftShare` once.

- **One view for every angle and rotation: from the LEFT end, like a clock** (0° up, 90° towards the
  viewer of the drawing). Clockwise is +x, so x right, y up, z towards you is right-handed. The end
  view beside each row draws exactly what `Resolve` returns.
- **Sizes are never signed.** Whether power enters or leaves (`Delivers`) and the rotation give the
  sign. A driven gear is pushed the way the shaft turns, a driving one is held back.
- **Axial force: a right-hand tooth gives F_x = −tan β × the tangential part.** Anchored by walking
  a screw line numerically and by two mating gears pushing each other equally and oppositely, not
  by the hand rule from memory.
- **Belt pull is 1,5 / 2 / 1 × F_t** (V-belt, flat belt, chain), from the tension ratios 5 and 3 that
  Mott uses, read from published lecture notes on that book. `Known` takes the belt maker's figure.
- **A bevel gear is the cylindrical gear with its pitch surface tilted by the cone angle**, straight or
  spiral. `TipRight` says where the small end is, `HelixAngle` holds the spiral angle, `Diameter` the
  MEAN pitch diameter. The hand is the same screw as on a cylindrical gear whichever way the cone
  points, which is the gear makers' definition too. `ElementForces` is signed for it: away from the mate
  and away from the tip, because a spiral can turn either round. Anchored by a tooth walked on the cone, by a
  mating pair, and by Machinery's Handbook's rule for the thrust of a left-hand pinion.
- Ring gears and worms are entered by hand; a ring gear would need the radial sign turned.
- A reversing torque turns the tooth forces round too, and only one rotation is calculated.
  `Remarks()` asks for the second run.
- In tests, `ExampleAsForces()` is the example with its rows resolved, for changing one force at a time.

**Bearings, loads and notches sit on a segment** (`ShaftAnchor`, `Services/ShaftSpot.cs`), at a distance from
its left edge or in its middle (no distance). Measuring from the left end of the shaft stays as a choice.

- The calculation still reads only `Position` and `BearingA/B/C`. `Follow()` works them out from the anchors;
  the form, `Validate` and `Calculate` call it. Setting `Position` on an anchored part has no effect.
- The anchor holds the segment itself, not its number, so inserting one moves nothing to another segment.
  When its segment is removed, a part is open again (position NaN) and Validate asks for a place.
- `ShaftSpot.StandsOn` is the segment a part is found on, also one measured from the left end; the form shows it there.

**The form has no cards for bearings, loads and notches: they are added on their segment** (Dec 2026, the
user's idea). Each segment opens a palette of small pictures; a part is one line that unfolds to its fields.

- A new part sits in the middle of its segment. One without a place (its segment was removed) stands under
  "Not on a segment"; loads and notches keep their fields there, bearings are simply gone.
- **A is always the left bearing.** `AddBearing`, `RemoveBearing` and `OrderBearings` in the engine swap the names
  with all that belongs to them, and C takes over the name of a removed A or B. A fresh form has no bearings.
- Folded fields stay in the DOM (`hidden`), because the drawing leads to them: `mekanikaGoToField` in
  `shell.js` unfolds first. A click on a segment in the drawing opens its palette.
- **`Shared/ShaftSymbol.razor` draws the parts as an assembly drawing does**, cut above and below the whole
  shaft, for the drawing, the palette and the lines alike. A new element needs a `ShaftShape` and a tile.
  They are symbols. `ShaftShapes` holds the layout of both drawings of the shaft: `Height` lowers the shaft so that a
  large gear stays in proportion to it, `Apart` narrows parts that stand close together, `Marks` puts the arrows.
- **The forces (`Shared/ShaftForce.razor`) stand above the part, never on the axis**, where the keyway is: F_y an
  arrow up or down, F_x one along the shaft, F_z the circle beside them. They go higher when a neighbour is in the way.
- The lettering in `Sketch` looks for free room (`Free`), and the height of the picture follows from it.
- A link carries the segment number and also the position from the left end. An old link has only the latter.
- `Example()` has plain positions, which the tests change; the page puts them on segments.

**Everything that can fail reaches the verdict through `Findings()`**, not only a table row: both
safety factors, tilt at each bearing, deflection, resonance band (1/1,25 to 1,25), and range. A new
check has to be added there, and `Every_failed_check_reaches_the_findings` is the test for it.

**Bearing stiffness is optional, one radial value per bearing** (`BearingStiffnessA/B`, N/µm, null =
rigid). With two bearings it changes no force and no safety factor; it adds the straight line between
the two bearing displacements. `Growth…` takes that line out before advising a larger diameter, since
a thicker shaft does not stiffen a bearing. No typical values are offered: the number is the maker's.

**Bearing C is optional (`BearingC` null = none), and only its force comes from the beam.** `CalculateBeam`
solves the shaft on A and B, pushes with a unit force at C and scales it until the shaft stands where C
stands; `Reactions` then does the statics with that force as one more load. So a shaft on two bearings
runs exactly as before, and moment line and equilibrium cannot disagree with the forces.

- Every place that needs "the bearings" loops over `Supports` (inputs) or `Bearings` (results). Never
  write A and B out by hand again. `AxialBearing` is a name, "A", "B" or "C".
- `BearingOffsetCY/CZ` is the misalignment from the line through A and B. `MisalignmentForce` is what
  0,01 mm at the worst bearing does; it is the same whichever bearing is called C (tested). Above 25 % of
  the largest bearing force it is a finding, so most short shafts come out amber. That is meant.
- With springs or an offset the forces move with the diameter, so `ForcesFollowTheDiameter` replaces the
  "x % larger" advice with a sentence.
- A bearing without a place has position NaN, never 0, which is a real place on the shaft: the page once
  calculated a bearing nobody had put anywhere.
- Anchors: two equal spans against the closed form with shear (11/8 P, 5/4 wL when slender), offset
  alone, rigid body on three springs, critical speed of two spans = one span. No play, no bearing D.

**The bearing loads go to the bearing pages as a `BearingHandoff`**, in the same URL fragment as a
shared link but with the key `shaft`. The page then fills in the loads and waits on the form, since no
bearing is chosen yet, and `BearingHandoffNote` says what to watch (bore, axial force on an NU bearing,
the pair's own axial force). It opens in a new tab because the shaft page keeps no state when left.
`OnBearingTypeChanged` on the roller page restores the handoff's axial force instead of zeroing it.

**Deliberate simplifications, all on the page:** a bearing without a stiffness is a rigid point (below
L = 10 d a remark says that its give can equal the shaft's own bending); no gyroscopic effect; no press-fit factor; infinite life only; compression is taken as if it were tension.
Bending is always fully reversed and an axial force always steady, because the shaft turns under a
load that stands still. A load rotating with the shaft (unbalance) is therefore not covered.

**A material the recipient does not have stays EMPTY** when a link is opened, and Validate asks for
a steel. The other pages fall back to their current selection; here that would be a strength
nobody chose. The select lists steels only (E 185–220 GPa), since 0,5·S_ut is a steel rule.

**Sentences in a list inside an alert need a trailing space**: the PDF takes `textContent`, which
runs `<li>` items together ("…178 mm).The safety factor…").

### **Spline — `/spline` (Dec 2026)**

Involute splines (DIN 5480, or own diameters) and straight-sided ones: pressure on the flanks, shear of the teeth,
torsion of the core, the ring of the hub. `Services/SplineEngine.cs`, `Pages/Spline.razor` (`SplineDrawing`,
`SplineToothDrawing`), `Tests/SplineTests.cs`. **`IsVerified = false`**: no reference report.

- **Sources are in `references/spline/` (Dec 2026)**: AGMA 945-A18, ISO 4156-1:2021, ANSI B92.1-1996, DIN 5480 Part 16 (tools only) and
  papers. DIN 5480-1 (only a withdrawn draft was seen), DIN 5466 and ISO 14 are still missing. **No DIN or ISO size table is embedded.**
- **k = 0,75 gives the pressure of the DIN 5466 / Niemann factors within 1 %** for the one spline a paper quotes them for.
- **Two sets of checks, never mixed.** `SplineEngine` is static (k, 0,9 R_e, safety 1,5). `SplineFatigue` is Dudley's method for torque
  cycles from AGMA 945 Clause 10 and Machinery's Handbook (load sharing 2, its own low limits, safety 1), checked in inches against
  the handbook. The user agreed to embed its tables (Dec 2026). L_w and L_f are swapped in AGMA's Eq. (9)/(10).
- **0 cycles means not checked, and the verdict says so.** Straight-sided splines have no published method. A material softer than 160 HB
  is refused when cycles are entered; the hardness is estimated as R_m / 3,4 unless chosen.
- **The shear of the teeth is taken in the middle of the flanks (d_m)**, not on m z: the profile shift of DIN 5480 can put that circle at
  the tip of the hub's teeth. Not used: AGMA's wear limits for a hub that rocks, and the bending of the shaft's teeth (no limit given).
- The useful length is AGMA 945 Eq. (7): the checks for torque cycles count no more than that, the static ones the whole length.
- **The limit is 0,9·R_e of the weaker part, as on the parallel key**, not a method of a spline standard. A hub that
  slides under torque needs its own limit; the page refuses to guess one.
- **The shaft often decides, not the teeth**, so a longer hub is not the advice then.
- Not modelled, and said on the page: uneven load along the length (DIN 5466), fatigue of the shaft at the end of the
  spline, bending moment and transverse force, wear, the fit, the dimension over pins.

### **Three-Gear Train — `/gear-train` (Dec 2026)**

Pinion, idler, wheel; any angle between them. `Services/GearTrainEngine.cs`, `Pages/GearTrain.razor`
(`GearTrainDrawing`, `GearTrainWidthDrawing`), `Tests/GearTrainTests.cs`. **`IsVerified = false`**: the meshes run
through the engine that was compared with reports, what a train adds was not compared.

- **Each mesh is a `GearPairEngine`; no ISO 6336 equation is repeated.** The smaller gear of a mesh is its gear 1
  (`Turned(mesh)`), so sides are swapped when a result is read. Use `RootStress(mesh, side)` and its siblings.
- **Root of the idler: Y_M = the smaller of 0,7 (ISO 6336-5, 5.3.3) and Annex B of ISO 6336-3**, with R = −1,2 × lower /
  higher load. M was read off the page image of Table B.1. The factor multiplies σ_FP. Each FLANK of the idler is
  loaded once per turn, so the load cycles are not doubled.
- **K_V: a train has two resonance speeds** (ISO 6336-1, 6.4.7.5). They go in through `TrainResonanceSpeeds` on
  `GearPairEngine` and the higher K_V counts. Without that property both services give what they gave before.
- **x2 and x3 follow from the two centre distances**; only x1 is free. The idler has one tooth thickness, therefore
  the allowances come from DIN 3967 and not from the backlash of a pair.
- **δ is the angle by which gear 3 leaves the row, up is positive.** It changes only the force on the idler's shaft
  and the room between gears 1 and 3. Turning the rotation round has the same effect as −δ.
- **Scuffing and micropitting are left to the gear pair page**, linked per mesh. That page knows neither Y_M nor
  the train's K_V, so its S_F for the idler is higher. The K_A list has to stay the same on both pages.
- K_Hβ uses the representative shaft of the gear pair, for each mesh. An idler on an overhung pin is worse; own value.
- Not modelled: power taken off at the idler, internal gears, reversing drives, tip shortening, webs and bores.

### **Planetary Gear — `/planetary-gear` (Jan 2027)**

Sun, 1 to 12 planets, ring; any of sun, carrier, ring fixed and any other driving. `Services/PlanetaryGearEngine.cs`,
`Pages/PlanetaryGear.razor` (`PlanetaryGearDrawing`, `PlanetaryWidthDrawing`), `Tests/PlanetaryGearTests.cs`.
**`IsVerified = false`**: no reference report. Speeds, torques and load cycles rest on closed forms and a count.

- **`GearStageEngine` is the base of this and of the gear train**: common inputs, building a mesh, Y_M of the middle
  gear, safety, the search for the largest power. A change there changes both pages.
- **Seen from the carrier it is a gear train with the planet as idler.** Each mesh runs with the speed relative to the
  carrier and one planet's load, T_s/N; K_A·K_γ goes in as the application factor.
- **`ContactsPerTurn1/2` on `GearPairEngine`** (default 1) counts N contacts per turn on sun and ring.
- **K_γ = 0,9 + 0,1·N** is the upper end of the table in Arnaudov and Karaivanov, *Planetary Gear Trains*, for a floating sun, 3 to 8 planets.
  Tentative by their own words; the user can enter a value.
- **K_V: ISO 6336-1, 6.4.7.4 a)**, with c′ and not c_γ. Only an estimate, and for a ring that does not turn; otherwise a remark.
- **η₀ covers both meshes with the carrier held still.** Losses apply to the rolling power only. Strength uses the torques
  without losses, which differ from those on the page by less than the losses themselves.
- **At the reference centre distance the ring's tips run into the planets' roots** in nearly every gear; about half a
  module more cures it. The example (21/27/75, m 2, a 48,9, x_s 0,3) lies in a narrow window, as on the internal gear page:
  Σx of the inner mesh has to stay above −0,5.
- The links per mesh open the pair pages with K_γ in the power. They know neither N contacts per turn nor Y_M.
- Not modelled: stepped or double planets, several stages, carrier and pins, planets at unequal distances.

### **Column Buckling — `/buckling` (Jan 2027)**

A straight bar under compression: Euler and Johnson about both axes, the secant formula for a load beside the middle,
buckling of thin walls. `Services/BucklingEngine.cs`, `Services/SectionDimension.cs`, `Pages/Buckling.razor`
(`BucklingDrawing`, `BucklingCurveDrawing`), `Tests/BucklingTests.cs`. Under General. **`IsVerified = false`**.

- **The method is Shigley's** (Euler, Johnson, secant), checked against his worked problems. It is not Eurocode 3
  and not AISC; the page says so. Its safety is asked for as a whole, therefore 3 by default.
- The section comes from `MomentOfInertiaEngine`; an angle buckles about its principal axes u and v.
- **Yielding with bending is found as a load, by halving**, because the stress does not grow in proportion to the force.
  The safety is that load divided by the force, never R_e/σ.
- End conditions carry Shigley's recommended values; the theoretical ones are separate choices ("ideal").
- Walls: plates with 4, a free edge by G(t/b)², a tube with the factor of NASA SP-8007 (1 − 0,901(1 − e^(−√(r/t)/16)), r/t below 1500).
- A safety is judged by the two decimals that are shown, so "3.00" is never "Low".
- Not modelled: torsional buckling of open sections, a load from the side, bars with steps, creep.

### **Bolt Circle — `/bolt-circle` (Dec 2026)**

Equal bolts on one circle through two rigid flanges, under torque, transverse force, axial force and bending moment.
`Services/BoltCircleEngine.cs`, `Pages/BoltCircle.razor` (`BoltCircleDrawing`, `BoltCircleSectionDrawing`),
`Tests/BoltCircleTests.cs`. **`IsVerified = false`**: Example B2 of VDI 2230 Part 1 is reproduced, no report for a
whole flange.

- **It has its own VDI 2230 chain and does not call `BoltCalculationEngine`**, because that one has open deviations
  from the guideline (`references/kisssoft-karsilastirma.md`). Shared are the bolt data, `MinEngagementFactor` and `EnduranceLimit`.
  The same bolt can therefore get other numbers on the single bolt page. When that engine is corrected, merge the two.
- **Torque and transverse force are carried by friction alone.** The shear in the thread is shown for information.
- **The bolt that slips first need not be the one that is pulled most.** Each check takes its own worst bolt.
  With a rotating flange every bolt passes through the worst place, and the slipping load alternates (1,8 instead of 1,2).
- **Fatigue: σ_A = 0,85·(150/d + 45)**, for threads rolled before heat treatment, independent of the class.
- Not modelled: flanges that bend (VDI 2230 Part 2), prying, fitted bolts, gaskets, washers, temperature.

`Shared/NumberField.razor` is a labelled number field for new pages. `DrawingTests` counts its `Id` as a field.

### **The QA reports on the eight newest modules (31 Dec 2026)**

Two reports, disc spring to bolt circle. No calculation error found; mostly their formulas are ours, so that is a check
of the arithmetic, not of the method. What held was fixed. To know before the next one:

- **Result tables scroll in their card from 960 px down, not 760.** Beside the menu a card is narrower on an 800 px
  window than on many phones; five pages lost their last column there. The browser tests look at 780 and 862 px.
- **`NumberField` has `min="0"` unless `Min="@null"`.** A signed input (δ, x1) needs that.
- **Did not reproduce:** the O-ring page refusing a negative number in silence. It has no `<form>`, and its own alert appears.
- **Not a fault:** the O-ring suggestion for a face seal on Ø64,8 breaks a limit. Every listed ring at every depth does;
  AS568 has none between 62,87 and 66,04 mm, and the page says what stays open.
- Left as it is: a disc spring pressed past flat is still calculated, in red and with "Beyond flat".

### **Parallel Key — the Nov 2026 review**

Driven from the user's own browser test notes (Joplin, `Business / Programlar / Mekanika`),
checked against the code, then fixed. **Every finding in that note reproduced**; the numbers
below are from `Tests/KeyConnectionTests.cs`, which now carries one anchor per fix.

Seven were wrong in the **unsafe** direction or contradicted the page's own text:

- **The key material reached the shear check only.** Both flanks of a contact pair carry the
  same pressure, so the weaker of the two materials governs. A C45 shaft and hub with an S235
  key reported exactly the same pressure safety factors as an all-C45 joint and a verdict of
  "✓ OK", while the key's own flank sits at 219,3 MPa against an allowable of 211,5 — i.e.
  S = 0,96. The allowable is now `0,9 · min(R_e,part, R_e,key)` and the results name which
  part supplied it, because otherwise a soft key changes the answer with no visible cause.
- **Degenerate geometry kept the PREVIOUS run's stresses.** `CalculateStresses` wrote its three
  fields only inside `if (area > 0)`, and the page reuses one engine instance across *Back to
  Input* — so re-running with l = b showed `l_eff 0,0` and `A 0,0` in the geometry table above
  a full set of safety factors from the run before (p_shaft 555,6, S 0,70/0,42/1,11). Always
  assigned through `SafeDivide` now. **This class of bug is invisible to a test that news up an
  engine per case**; the test for it deliberately calls `Calculate()` twice on one instance.
- **Zero contact area returned the 999 sentinel**, which painted all three rows green: a fresh
  form with l = b produced an impossible key reported as "✓ OK" three times. The torque is
  validated positive before `Calculate`, so a zero pressure means a zero area — a key that
  carries nothing, and the honest factor is 0.
- **l < b was silently replaced by `0.9 * l`.** On a 12 mm wide key, l = 10 reported
  `l_eff = 9,0` and a safety factor to match. (The note guessed the hidden floor was 0,75·b;
  it is 0,9·l. The two coincide at exactly that test point, which is how the guess looked
  right.) No fallback now; the page refuses it.
- **t₁ ≥ h fell back to bearing on t₂**, reporting a working joint (S_hub 1,94) for a key
  buried flush in the shaft with nothing standing proud to reach the hub. And **t₁ > h was
  taken at face value**, so entering 9 on an 8 mm key *improved* S_shaft from 2,94 to 5,29.
  Bearing height is capped at h, the hub height is `h − t₁` with no fallback, and both are
  refused in the page's validation.
- **No length limit existed.** DIN 6892 stops crediting key length at about 1,3 d — the shaft
  twists along the key and the far end stops taking its share — and the page's own text said
  so while nothing enforced it. A 100 mm key on a 40 mm shaft was rated on all 88 mm of
  bearing length and came out S_hub 4,09; on `l_tr = min(l_eff, 1,3 d) = 52` it is 2,41.
- **The required length was sized for S = 1,0 while the status column demanded 1,5.** At
  T = 820 Nm it returned exactly the 50 mm key already fitted, margin 0, next to a hub factor
  of 1,08 marked "⚠️ Marginal". `TargetSafetyFactor` (1,5) now divides the allowables.

Two were presentation, and both mattered:

- **The allowables were computed and never shown.** p_allow and τ_allow are rows in the
  Stresses table now, each naming the part it came from, with the formula under the table.
  A reader could not otherwise check what a safety factor was measured against — or notice
  that the key material now takes part.
- **The reference content's formula block had a EURO SIGN in it.** `A&#8341;&#8364;&#8331;`
  rendered as "Aₕ€₋" for `A_hub`, and `l&#8337;&#8319;&#8331;` put a *superscript* n
  inside `l_eff`. Unicode has no subscript f, u or b, so "shaft" and "hub" cannot be spelled
  in subscript characters at all. The `<pre>` blocks use plain `A_shaft` / `l_eff` notation
  now and the file says not to go back. **`clamp-connection.html:34` and `gear-pair.html:36`
  still carry the same mangling** — fix them in those modules' own passes.

**One thing the review introduced and then had to fix:** past the 1,3 d limit there is no key
length that reaches the target, so printing `l_req 75` *and* a positive margin against it
contradicted the warning right below. Those two rows read "not reachable" in that case.

**Open, and waiting on the standards** (`references/key-connection/`, gitignored):

- **The module advertised DIN 6892 and does not implement it** — the allowables are
  `0,9 · R_e` / `0,6 · R_e` practice values, not 6892's f_S and f_H support and hardness
  factors, equivalent torque, or its treatment of cast iron (where 0,9 · R_e is a stand-in
  for a material with no real yield point). **Dec 2026: the claim was narrowed rather than
  left standing** — description, keywords and `VerificationStandards` no longer name 6892,
  and `IsVerified = false` with the reason beside it. Implementing 6892 and promoting the
  flag back still waits on the standard.
- **The DIN 6885 suggestion table stops at 130 mm** (the standard runs to 500: 36×20, 40×22,
  45×25 …). Above 130 the page simply offers no recommendation, which is honest but thin.
- **`RequiredKeyLength` rounds up to 5 mm, which is not a standard length.** DIN 6885-1 has
  its own series (… 28, 32, 36, 40, 45, 50, 56 …). The label says "rounded up to 5 mm" rather
  than implying otherwise, and the content text points the reader at the series.

**Not in scope and now stated on the page:** the shaft's own torsion/bending check with the
keyway's notch effect, and key forms B and C (`l_eff = l − b` is the round-ended form A).

### **The Nov 2026 review — the other eleven modules**

Same exercise as the parallel key above, driven from the user's own browser test notes
(Joplin, `Business / Programlar / Mekanika`, one note per module), checked against the
code, then fixed. **Every finding that was acted on reproduced first.** Anchors live in
`Tests/` — `InterferenceFitTests`, `TaperFitTests`, `MomentOfInertiaTests`,
`ClampConnectionTests`, `BearingTests`, `SpringTests`, `SingleBoltTests`,
`GearReviewTests`.

Three patterns ran through all of it, and they are worth recognising before the next
module is written:

- **A factor that is definitionally constant is not a check.** The single bolt's "loss of
  clamp" was `FK_min/FKR_min`, which is 1,00 by construction because `FM_min` is *sized*
  as `FKR_min + FZ + FPA` — and it was coloured red, so every user who entered a required
  clamp force saw a FAIL at exactly 1,00 with the page's own text explaining it away.
- **An input that reaches nothing is worse than a missing input**, because the user
  believes it was considered. The single bolt zeroed its transverse force and bending
  moment on every run; the torsion spring's winding direction changed no number at all;
  the gear module's bending-moment property was never read by the engine.
- **A sentinel of 999 paints an impossible design green.** Key connection, interference
  fit and the bearings all did this somewhere. Zero capacity is a safety factor of 0, not
  of infinity.

**Non-conservative findings, by module.** Each of these made a design look safer than it is:

| module | what was wrong | size |
|---|---|---|
| interference / taper fit | a HOLLOW shaft's peak stress is at its BORE (σ_r = 0, σ_t = −2p/(1−Qi²)), not at the fit surface | 34 % at Qi = 0,8 |
| interference / taper fit | torque and axial force checked separately though they share one friction interface | 1,28 and 1,59 on a joint at 0,90 |
| interference fit | yield checked only in the operating state; rotation and a hot hub both RELIEVE the interference | S 2,43 shown as 59 |
| taper fit | self-locking decided by a fixed 7,5° threshold, and a self-releasing cone reported the MAGNITUDE of its negative axial factor | +232 kN where the answer is "none" |
| taper fit | stresses read at the mean diameter; with constant D_a the pressure rises towards the SMALL end | 6 %, and 0,85 → 0,60 on a 1:2 cone |
| moment of inertia | an angle buckles about its PRINCIPAL axis; the text said to use min(rx, ry) | Euler load 2,4× too high |
| clamp connection | no torsion in the bolt check (VDI 2230 σ_red) | 78 % of yield shown for 88 % |
| clamp connection | a preload past yield was believed, and hub stress ran on the MEAN pressure | S 4,00 "OK"; 7,65 vs 4,87 |
| ball bearing | static Y₀ taken from the catalogue column, which holds DOUBLE ROW values | P₀ 3,33 kN vs 2,50 |
| roller bearing | a tapered bearing's own induced axial force, 0,5·Fr/Y, never mentioned | P 5000 N for a bearing at 1563 N of thrust |
| compression spring | the seating factor DIVIDED into the slenderness, inverting the whole ranking | the worst seating read "No buckling — OK" |
| extension spring | hook bending moment arm was the BEND radius, not the loop radius | 298 MPa for 576; SF 3,99 for 2,07 |
| extension spring | max force from the body alone; the hook reaches its limit first | 150 N quoted where the hook allows 103 |
| torsion spring | bore scaled the INNER diameter where EN 13906-3 scales the mean then subtracts the wire | 0,5 mm at n = 2, on the mandrel check |
| single bolt | F_Q and M_B zeroed on every run | a joint needing 33 kN of clamp force read "OK" |
| single bolt | surface pressure judged on head-on-WASHER against the PART's limit | SF 1,24 for a part at 4,41 |
| gear pair | Y_B graded on s_R/m_n, the INTERNAL gear's criterion; external uses s_R/h | Y_B 1,000 for 2,03; S_F 2,99 for ~1,5 |
| gear pair | no interference checks at all on the external pair | "meets ISO 6336" for a mesh that cannot happen |
| gear pair | a safety factor below 1,00 read "Marginal" | S_H 0,84 not a FAIL |
| gear pair | the undercut limit ignored the tool tip radius | x = −0,15 undercut, no warning |

**Two diagnoses in the notes were right about the symptom and wrong about the cause**, and
both are worth keeping:

- Key connection: the hidden length floor was `0,9·l`, not `0,75·b` — they coincide at
  exactly the note's test point, which is how the guess looked right.
- Bearings: the "L10h shown as 11.3k on one page and 1951 on the other" was not an
  inconsistency. Both pages use the same formatter; the magnitudes differed.

**Things the review itself got wrong, before they shipped:**

- A blanket character map over the `<pre>` blocks turned `K_V` into `KF` and `I_y` into
  `Ik`, because one entity was standing in for F, V *and* B depending on where it sat.
  **Never sweep those by regex** — the mangled characters are ambiguous by construction.
  Each block was rewritten by hand with the symbol it means.
- A test asserting that standstill always governs the interference fit's yield check was
  wrong: at 10 000 rpm the centrifugal hoop stress added at the hub bore outweighs the
  pressure it relieves, so the rotating state genuinely governs there. The engine was
  right; the test's premise was not. **Both states have to be evaluated**, which is the
  point.
- The taper fit cannot use a single "resultant capacity" the way the cylindrical fit does:
  the wedge opposes an axial load and does nothing to a torque, so the two capacities
  differ. It uses an interaction ellipse instead, which reduces exactly to each separate
  safety when the other load is zero.
- **A new engine output is worthless until the page actually feeds it.** The review added
  `MaxWorkingDeflection` so the buckling and coil-clearance checks would run at the stroke
  the user asked for instead of at the solid length. `Pages/CompressionSpring.razor` keeps
  L_1 and L_2 in its own fields and computes the stresses itself, so it never wrote
  `engine.Length1` / `engine.Length2`: the new field stayed 0 and both checks silently fell
  back to the solid-length deflection - 50 mm on the page's own example where the stroke is
  25, which flags a short-stroke spring as buckling. It shipped that way for one deploy and
  was caught by reading the live page, not by a test. **Passing the lengths through then
  needed a guard**: `CalculateSpringRate` treats two lengths as measured test points and
  takes the rate from (F2 - F1)/(s2 - s1), which with no forces is 0 - 0, so the rate would
  have collapsed to zero. The forces are what make a pair of lengths a test point.

**Equation blocks are plain ASCII now, in every content file.** Nine of the thirteen were
spelling subscripts with whatever Unicode modifier letter looked closest — several of them
*superscripts*, so they rendered raised where a lowered letter was meant, and the key
connection's euro sign was only the most visible case. `wwwroot/content/*.html` `<pre>`
blocks use `F_t`, `sigma_F0`, `K_V`, `L10h`. Prose outside `<pre>` keeps real `<sub>`
markup, which is correct and legible. A scan for the offending code points is two lines of
Python; run it before adding a block.

**What is deliberately NOT implemented, and now says so on the page:**

- single bolt: VDI 2230's eccentric branch (R3–R5). The input field is `l_A`, the load
  *introduction* distance that feeds Table 5.2/1 — not the eccentricity `a`, which it was
  labelled as. Read as eccentricity its behaviour looked badly wrong (e = 10 mm took the
  fatigue safety from 8,4 to 26,2); the fall in n is correct for `l_A`, and it is the
  eccentric branch that would have raised the bolt force.
- single bolt: thread stripping is checked against a practice minimum engagement by
  material (0,8·d steel, 1,5·d cast iron, 2,0·d aluminium), not VDI R9.
- clamp connection: the single-slit lever effect, which is why `IsVerified` is still false.
- ball bearing: ISO 281's e and Y for the 15° angular contact series depend on i·Fa/C0; the
  single catalogue pair is used for the whole range and the results flag it.
- gear pair: the bending moment is treated as a concentric circular interface. A multi-bolt
  flange is not one.

**Still waiting on sources** (`references/<module>/`, gitignored — nothing dropped there is
ever committed): DIN 6885-1 above 130 mm and its length series, DIN 6892's permissible
pressure method, EN 10270's wire-diameter-dependent Rm for the grades other than SH and DH,
ISO 281 Table 3 for the 15° series, and catalogue values for the roller, tapered and angular
contact rows (NU314's C0 looks wrong). The deep groove rows were checked in Jan 2027.

**The one unsettled public claim was settled in Dec 2026** by narrowing it: the key
connection no longer advertises DIN 6892, and its flag is `false`. See the parallel key
section.

### **The Nov 2026 re-check of the fixes**

The user re-tested all thirteen routes in a browser after the round above and recorded a
"Yeniden Kontrol — 15.11.2026" section per module (Joplin, `Business / Programlar /
Mekanika`). Every earlier finding was confirmed fixed and the numbers reproduced; what came
back was a short list of new ones, which were verified against the code and then fixed. Two
patterns are worth carrying forward.

**A fix can land on the far side of the right answer, and a test whose doc comment is right
can assert the wrong thing.** The compression spring's coil pitch had been moved from
`(L0 - 2d)/n` to `L0/n` for an open end. The correct relation is `(L0 - d)/n`:
`L_0 = n·p +` the axial length the ends take up, which is `d` for a plain unground end,
`3d` for a squared unground one and `2d` for squared and ground. `SpringTests` already said
"the pitch is (L0 - d)/n" in its own summary — directly above an assertion that checked
`80.0 / 8.0`. Read the assertion, not the comment.

**A quantity that is 1,00 by construction is still 1,00 by construction when it is renamed.**
The single bolt's clamp margin had been fixed for exactly that (it was `FK_min/FKR_min`, and
`FM_min` is *sized* as `FKR_min + FZ + FPA`). The slip safety factor beside it was
`FK_min·μ_T·q_F/F_Q`, and `FKR_min` is itself `F_Q/(q_F·μ_T)` whenever slip governs it —
so it too read 1,00 for every joint with a transverse load, in red. Both now measure against
`F_M,zul/α_A − F_Z − F_PA`, the clamp force the bolt can be relied on to deliver, and when
slip sets the requirement the two rows agree exactly — which is the check that they are
margins rather than identities. On the reviewer's case: 1,00 → **0,19**.

**The non-conservative ones:**

| module | what was wrong | size |
|---|---|---|
| taper fit | self-locking tested μ_s/cos φ > tan φ, i.e. μ > **sin** φ, which is less strict than the classical μ > tan φ | 0,1 % at 1:10, 3 % at 1:2 |
| single bolt | S_slip was 1,00 by construction (above) | 1,00 against 0,19 |
| ball bearing | the matched-pair option doubled X₀ and Y₀ but left C₀ the single bearing's, so choosing a pair **halved** the static safety it should roughly double | S₀ 2,12 against 4,24 |
| gear pair | the tip tooth thickness was only flagged below 0,2·m_n; a case-hardened gear wants 0,4·m_n | 0,23·m_n drew nothing |
| roller bearing | only the PRODUCT e×Y was range-checked, so e = 5 with Y = 0,1 passed and the axial load then never counted at all | — |
| compression spring | a working length below the solid length was computed: F₁ = 447,7 N and τ = 1200 MPa for a force that cannot exist | — |
| single bolt | a bolt shorter than the stack it clamps still produced every safety factor (thread engagement −8,0 mm) | — |

**The taper fit's cos φ, since it will look like a regression to anyone comparing numbers.**
With the normal force on the slant surface `N = p·(π·d_m·L)/cos φ`, the wedge drives the hub
off with the axial component `N·sin φ = p·area·tan φ`, and friction resists with the axial
component of `μN`, which is `μN·cos φ = p·area·μ` — the cos φ of the slant area and the
cos φ of the projection cancel. So the criterion is `μ_s > tan φ` and the three axial forces
carry a bare μ. The torque capacity keeps the projected area `π·d_m²·L/2`, the usual
engineering form, which drops a cos φ of its own; under 0,2 % for every self-holding taper
offered. The worked example moved 53,53 → 53,48 kN, 26,79 → 26,74 kN, 18,76 → 18,72 kN, and
the 1:2 nut force 179 → 188 kN. **1:30 was also labelled "DIN 254, non-self-holding"** and is
nothing of the kind — half angle 0,95°, tan φ = 0,017. Every ratio in that list is
self-holding; the non-self-holding machine taper is the steep 7:24, still not offered because
nothing here models its retaining mechanism.

**Where a verdict and the table under it disagreed, the table was right.** Four of these:

- **A status cell must not stay green under a FAIL verdict.** On both gear pages ε_α, ζ₁
  (at 0,000), S_F and S_H kept "✓ OK" beside a verdict saying the geometry is not workable.
  `GatedClass` / `Gated` in `GearPair.razor` now render "— geometry invalid" for every
  contact-based row when a check that describes the *mesh* has failed.
- **Not every entry in `InternalGearWarnings` is an interference check.** The ISO 6336-3 rim
  thickness limit sits in the same list, so a thin annulus rim was reported as interference
  and sent the reader after the involutes. The band names the failing checks now
  (`GeometryFailureHeadings`), and `GeometryFailuresAffectTheMesh` keeps the rim limit from
  invalidating results that are in fact valid — the teeth mesh perfectly well, the rim is
  simply outside the standard's root model.
- **A tooth form that could not be evaluated is not a safety factor of 0,00.** The summary
  table already said "not evaluable"; the verdict announced "the tooth root safety factor is
  0,00 — the calculated stress exceeds the permissible stress". No stress was calculated.
  It has its own branch, and `Iso6336ToothForm` now names the condition that failed with the
  two diameters instead of "Invalid geometry for tooth form calculation."
- **Micropitting reaches the verdict at the threshold its own row uses.** The row marks 1 to
  2 as marginal against "2 preferred" while the verdict only counted below 1,00, so the
  default pair read "the scuffing and micropitting checks above are satisfied" at
  S_λ = 1,09. Undercut reaches it too, as a named note rather than a FAIL: an undercut gear
  runs, but the ISO 6336-3 root model assumes a rack-generated fillet on an un-undercut
  flank.

**The single bolt's status bands were derived from one number and should not have been.**
`GetStatus(sf, min)` failed below `min` and called anything under `min*1.2` low, so a clamp
margin of 1,11 — which meets its 1,00 requirement, and which the engine itself only warns
about — was reported as a FAIL, while 1,28 came back "Low". `GetBandClass`/`GetBandStatus`
take both thresholds explicitly, matching the engine's own error-and-warning pair, and the
thresholds are stated under the table. A negative margin reads 0,00 rather than −0,93: the
separation case of the same joint already showed 0,00 for the same condition.

**Three findings did not reproduce**, and the reasons are worth keeping:

- The single bolt's "Under Head" washer does **not** clear when the joint type changes to a
  tapped hole — driven through→tapped→through twice in a browser, the flag survives.
  `OnJointTypeChanged` does not touch it and nothing else assigns it. What does reset it is
  New Calculation, which returns both washer flags to their defaults (off).
- δ_S and δ_P **are** on the results page, as the Elastic Resilience rows.
- The ball bearing's `Fa > 0,5·C₀` warning does fire (6205 at F_a = 6000 N, F_r = 2000 N).

**Left open deliberately, with the reason on the page:** the matched pair's *life* still runs
as one bearing under the whole load. ISO 281's double-row X and Y column is not carried, and
scaling C by 2^0,7 without the factors would overstate the life roughly fourfold — the
conservative half of a fix is worse than none when the halves pull opposite ways. The results
card says so and points at the manufacturer's matched-set values.

**Smaller things, each because the page said something it did not mean:** the clamp
connection's hub yield row read "✓ OK" for a lamellar iron hub whose own warning says to
treat the number as indicative; the torsion spring's allowable stress was labelled
"(0.70×Rm)" beside the 0,55·R_m of an opening load; the extension spring's "Expected Cycles
(body) ∞" sat under a governing hook; the interference fit blamed ISO 286 for a diameter
its own table does not reach; a taper cone that runs to a point also complained about d_i and
D_a, which are consequences; the gear pages' out-of-range pressure and helix angle messages
came *after* the geometry those angles invalidate; and the K_V / K_Hβ boxes returned fifteen
digits of a figure the standard quotes to three.

**Still waiting on sources,** unchanged from the round above: DIN 7190 itself; DIN 6885-1 above 130 mm and its length series; DIN
6892's permissible-pressure method; EN 10270's wire-diameter-dependent R_m for the grades other
than SH and DH;
ISO 281 Table 3 for the 15° angular contact series; and catalogue values for the bearings other than deep groove.

### **The shaft-and-hub re-test (26 Nov 2026) — the two interface fixes**

A second external model was given the four shaft-and-hub modules on the live
`2026.11.16-5123e7c` build and wrote them up. **That report checked out**: every figure in
it reproduces the modules' own worked examples, its validation-message counts match the
code (3 / 4 / 7 / 4 on all-zero inputs), its control counts are exact (22 / 16 / 12 / 14),
and the two contrast figures it quotes are right to the second decimal (`#6c757d` on
`#f8f9fa` = 4,446:1; `.nav-build` on the `#2B3550` sidebar = 3,33:1). Its two user-facing
findings were real and are fixed:

- **A select whose first option is `-- Select --` must not have a value behind it.**
  Taper fit's ratio select started unselected while the engine already held `TaperRatio = 10`,
  and the only validation was `<= 0` — so pressing Calculate with the select untouched
  produced a confident set of results for a 1:10 cone nobody chose, and the results table
  printed "1:10.00" as if it had been asked for. Every pressure, force and the self-locking
  verdict follow from that angle. Three places had to agree for the fix to hold:
  `OnInitializedAsync` no longer seeds the ratio, `ClearForm` no longer restores it, and
  `OnTaperChanged` now owns **all three** states of the select — standard taper reads the
  table, Custom seeds 1:10 only when there is nothing to keep, and **nothing selected clears
  the ratio to 0**. Leaving the last ratio standing in a disabled field is the same bug in a
  smaller box. The two messages are mutually exclusive on purpose: "Taper ratio must be
  greater than 0" on an untouched select sends the reader to a field they cannot type in.
  **The tell was in the report's own validation test** — all-zero inputs produced exactly
  four messages and not one of them was about the taper, which is only possible if something
  had already filled it in.
- **A FAIL in a table row is not a verdict.** Interference fit's combined-load check reported
  `SF_res 0,90 ❌ FAIL` and the page said nothing else anywhere: no banner, no note, and that
  row is the last of five in the bottom card of a long report. Taper fit and clamp connection
  have carried an overall verdict all along. `InterferenceFitEngine` now has
  `SafetyFactorMin` / `GoverningCheck` on the clamp's pattern and the page states the verdict
  with the remedy for the **governing** check — for the reason already recorded for the
  clamp: telling someone whose hub is yielding to tighten the fit makes the only failing
  check worse.
  - **The torque-only and axial-only factors are deliberately not candidates.** They are
    components of the resultant, which shares one friction interface and is never higher than
    either of them, so naming one of them as the governing check could only overstate the
    joint. `GoverningCheckIsNeverASingleLoadComponent` pins that.
  - **A thin hub does not make the hub govern — it makes slipping govern.** A thinner ring is
    more compliant, so it lowers the contact pressure: on the worked example at `D_a = 56` the
    hub safety is 2,37 while the torque safety falls to 0,38. The first test fixture for
    "hub yield governs" was built that way and failed for exactly that reason. The hub only
    governs when there is pressure to yield it, so the fixture tightens the fit instead.
  - `CombinedLoadGovernsTheWorkedExample` now carries the content file's printed numbers as
    an anchor, which is what keeps the page, the reference section and the engine from
    drifting apart. The report asked for its reference scenarios to become regression tests;
    this is that, for the one case that was reporting a FAIL in silence.

**What its SH-08 got wrong, and it is worth keeping.** It reported the clamp PDF at 2,13 MB
against 45–65 KB for the other three and put it down to a repeated page image in that module.
Neither `ClampConnection.razor` nor `InterferenceFit.razor` contains a single `<img>` or
`<svg>`: the only image `pdfGenerator.js` ever embeds is the **shared header logo**, the
1200×430 `wwwroot/logo.png` re-encoded through a canvas (`toDataURL('image/png')`) in
`addHeader()`, which runs once per page. `getLogoBase64()` gives up after 2 seconds and falls
back to a text header. So the split is one race on one code path — that run got the logo, the
other three got the fallback — and it is every module's PDF, not the clamp's. Compressing the
header logo once fixes all four; "optimise the clamp's image" would have been work on a file
that does not exist.

**Three things in it that are stale or copied**, for whoever reads it next: the tested build
is one commit behind `Services/Iso286.cs` being rewritten, so interference fit's "the ISO 286
table runs to 500 mm" message is already wrong on the next deploy; §7.5's "all seven numeric
inputs are reset" is Parallel Key's count, and clamp's `ClearForm` deliberately keeps the bolt
count, µ, M8 and class 8.8; and §9.1 lists clamp connection with no `label` findings although
its seven inputs have no programmatic name either.

**Still open from that report, untouched here:** SH-03 (no `label for` anywhere in the four
pages), SH-04 (the closed mobile drawer takes keyboard focus — no `inert`, no focus
management, no Escape), SH-05 (contrast), SH-06 (closed Dec 2026 — interference fit's Clear loaded 50/40/80 while
the other three go to zero), SH-08 above, and SH-09. It also did not test the one thing
CLAUDE.md already knew about these four: **a refused Calculate still does not leave the
results view**, so a shared link that fails validation leaves the previous link's results on
screen under the new banner.

### **The spring re-test (26 Nov 2026) — output integrity**

The same external model was given the four spring modules, this time reading the source as
well as driving the browser, and it was the better report of the two: line numbers, its own
evidence limits, and two places where it argued against its own finding. **All six of its
code findings reproduced.** Everything in its section 5 matches the modules' own worked
examples. Its one wrong call was a framing: `IsVerified` is rendered nowhere (grep it), so
the claim a visitor actually sees is `Description`, which is what got narrowed. Its section
3.2 "the live site hangs on Loading application..." did not reproduce — the site boots, and
`/limits-fits/` 404ing is just that commit not being deployed yet.

- **A refused Calculate must leave the results view — now true everywhere.** See the
  Developer Notes bullet above for the shape of it. Two things are worth keeping from
  fixing it: the four spring pages each carried the comment *"Calculate() validates, so a
  damaged link just leaves the user on the form"* directly above the share restore, which
  is precisely the assumption that was false — **a comment asserting an invariant is not a
  check**. And the report's own suggestion to defer `openedFromSharedLink = true` until the
  calculation succeeds was unnecessary: the banner is inside the `else` branch, so it goes
  when the results do. Verified in a browser on compression spring: results showing 7,46,
  apply a `Dm = 0` fragment, and the form comes back with its message and nothing of the
  previous run.
- **The PDF carried the numbers and dropped the sentences qualifying them.** The card loop
  processed tables, `.alert` and base64 images and nothing else, in three *grouped* passes.
  So the whole of disc spring's "What This Calculation Does Not Cover" list vanished behind
  its own heading — the last page of that report was a title and a footer — and the
  compression spring's note that **its static check is not EN 13906-1's own method** was in
  the page and not in the saved report. That is the worst way for this to fail: the number
  travels and the qualification does not.
  - `cardBlocks()` now walks one `querySelectorAll` with a comma-separated selector, which
    returns **document order** — that is what keeps a note under the table it belongs to;
    grouped passes reordered a card's own content even before anything was added. Elements
    inside a block that is drawn whole (a `<p>` in an alert or a table cell) are filtered
    out by `parentElement.closest('table, .alert')`, and `<li>` is never selected because
    its list draws it.
  - **Alerts wrap** (`splitTextToSize`, box height from the line count). They used to be
    forced onto one line by deleting characters off the end until it fit, so the remedy
    half of every warning was simply not in the report.
  - **`flowText` collapses whitespace before wrapping.** `textContent` brings the Razor
    source's newlines and indentation with it and `splitTextToSize` honours them — the
    first attempt printed prose with twenty spaces in front of every line but the first.
  - **The character map was missing `ν`**, which came out as `?` in the first run with
    prose in it. `ν κ Θ Φ`, U+2212 MINUS SIGN, `≈ √ ★` and the remaining sub/superscript
    letters are in it now. A map that was adequate for table cells is not adequate for
    sentences.
  - Card headers reserve 34 mm instead of 18, so a heading cannot be left alone at the
    bottom of a page.
  - **`index.html` carries `pdfGenerator.js?v=N` and changing the generator means bumping
    it.** This is the same rule already recorded for `viewer3d.js`, and it bit during this
    very change: the browser kept serving `?v=2` and two rounds of "the fix did not take"
    were really one stale script. Bumped to `v=3`.
  - Verifying it needs no PDF parser: wrap `window.jspdf.jsPDF` so the instance's `text()`
    records every string it is given and `save()` is a no-op, then call `generatePdf`. That
    is exactly "what text lands in the PDF", and it is how the six disc-spring items and
    the compression spring's note were confirmed present.
- *(The static check and R_m described here were replaced in Dec 2026; see "The spring standards
  round".)* **The three helical springs are `IsVerified = false` now, and their descriptions say
  "based on" rather than "according to".** The compression spring's own page states that
  its static check compares the Wahl-CORRECTED stress against 0,45·R_m where EN 13906-1
  checks the uncorrected stress against about 0,5·R_m (1,53 against about 2,01 on its own
  example — conservative), and that R_m is one value per wire grade rather than EN 10270's
  diameter-dependent curve (**not** conservative for thick wire). By this file's own rule
  that is `false` with the reason in a comment. Extension and torsion now state the R_m
  limitation on the page too, which compression already did.
- **SP-07, and why a machine epsilon was the wrong tolerance.** The disc spring's travel
  comparison carried `max(h₀,1)·1e-9`. Re-entering the FORCE the results print — one
  decimal — inverts to a deflection about 1,4·10⁻⁶ mm past the 0,75 h₀ limit, a thousand
  times that epsilon, and the page then warned about an overshoot it printed as 0,000 mm.
  The tolerance is half the last digit a deflection is printed to (5·10⁻⁴ mm) in the engine
  and on the page: **if two deflections print the same, they are the same.**
- SP-08: the torsion spring's content file said SF1 4,19 in two places where the page says
  4,20 (the unrounded value is 4,197). The page is the source for a worked example, so the
  file was corrected. SP-09: the extension spring's hook tip now reads the fitted hook's
  `MomentArmFactor` and names only the loops with a shorter arm; with a raised hook — the
  shortest of the six — it stops recommending a raised hook and offers a threaded insert or
  geometry instead.

**One new defect, found while trying to verify SP-09 through a share link.**
`ExtensionSpring.OnInitializedAsync` assigned its defaults — material grade, G, E, R_m,
hook type — *after* three `await`s, where the other three spring pages assign them first.
That is a race with the restore: the first await yields, the component renders,
`SharedCalculationLoader` restores the link on that first render, and then the continuation
of `OnInitializedAsync` put `"German"` and the SH grade back over it. **A link written with
a raised hook reproduced itself as a German hook** (L₀ 108,6 instead of 122,8), silently and
with the correct banner showing. Defaults belong before the first await in every page;
a scan of all fifteen found this one. It is also the reason the report's own SP-01 row for
extension spring shows German-hook numbers.

**Still open from this report:** SP-04 (no `label for` in the four forms), SP-05 (the closed
mobile drawer takes keyboard focus), SP-06 (contrast) — all three are cross-module and sit
on the Joplin roadmap as one maintenance round — and the **header logo's size**, which is
the real cause of the ~2,1 MB PDFs this report measured. That number is the corroboration
the shaft-and-hub round was missing: four different modules, all ~2,13 MB, one shared code
path, in a local run where `logo.png` loads instantly. Compressing it once fixes every
module's PDF.

### **The bearing re-test (26 Nov 2026) — the restore race, twice more**

Third report in the series, and the most careful: it separates browser observation,
independent arithmetic and source reading, says outright that "a source pattern was not
written up as a user-facing fault on its own", quotes the share payload verbatim, and
cites ISO and DIN product pages for its standards point. **All ten findings reproduced.**
Both worked examples (6205 and NU205E) match the content files to the digit, and its own
recomputation is right. Two of its findings were already closed by the spring round — it
was written against a 26 Nov snapshot with no `.git`:

- **BR-03** is SP-01 / the refused-Calculate bullet above. Ball bearing was one of the
  pages with three refusal points.
- **BR-04** is SP-02. Its "a section with a heading and no warning" is exactly the shape
  that fix was built for: `Where This Result Stops Being Reliable` is a `<ul>` of
  `rangeWarnings` with no table and no `.alert`, so the old generator printed the blue
  bar and nothing under it. Its list of strings to assert in a PDF text test
  (`aISO`, `not included`, `15°`, `single tapered roller bearing`, `optimistic`,
  `matched pair`) is still worth adding.

**BR-01 — the restore race, in a method call.** `BallBearing.OnInitializedAsync` ended
with `FilterBearings()`, after three awaits, and that method's first act was to clear
`selectedBearingIndex`, `selectedDGBBearing`, `selectedAngularBearing` and
`selectedBearingName`. Same race as the extension spring's: first await yields, the
component renders, `SharedCalculationLoader` restores the link on that render, the
continuation then wipes the selection. The two symptoms differ because of what else the
method does — it only rebuilds the *angular* list:

- an angular-contact link was unusable, because `selectedAngularBearing == null` is a
  validation error: the recipient got "Select an angular contact bearing" and no result;
- a deep-groove link still calculated, since C, C₀ and f₀ are their own restored fields,
  but lost the designation and with it the limiting speed — the report saw
  `Limiting Speed = not known` and "No speed check performed" for a link written from a
  6205. **A share link that silently drops the speed check is worse than one that fails.**

`FilterBearings()` now calls `ClearBearingSelection()` + `RefreshFilteredBearings()`, and
initialization calls only the second, before the first await. The type select, the
contact-angle select and Clear keep the combined one, because a bearing the filter has
just removed must not stay selected.

**The lesson is about the scan, not the page.** After the extension spring, all fifteen
pages were swept for this — but the sweep looked for *assignments* (`engine.X =`,
`selectedY =`) after an await, so a bare `FilterBearings();` did not match it. The sweep
that finds this one lists **every statement** after the first await, comments stripped
(strip them first, or a comment containing the word "await" makes the whole block look
late). Run that way it reports exactly four pages: the two already fixed, three auth
pages where post-await work is the point, and `single-bolt`, whose defaults moved before the
await when it got its share link (Dec 2026). A test runs this check now.

**BR-02 — the tapered coefficients were not in the share state.** `e`, `Y` and `Y₀` can
be typed in by hand, and `BuildShareState` carried neither, so a manual tapered link
arrived with all three at 0 and was refused with three "required" messages. The
catalogue route worked only because `OnBearingSelected` reloads them by designation. They
are in the state now and reapplied *after* `OnBearingSelected`, which is the same
treatment C and C₀ already had, with the same comment explaining why the order matters.
Verified: the report's own manual case reproduces at P = 5200 N.

**BR-05 — DIN 26281 came off the list, rather than being left to stand.** That standard
is ISO/TS 16281's modified *reference* rating life for universally loaded bearings —
internal load distribution, misalignment — and none of it is implemented. What is
implemented is the ISO 281 basic rating life with a₁ and the ISO 76 static check, so
`VerificationStandards` now reads ISO 281 + ISO 76 + DIN 628/720 and both descriptions say
so instead of "according to ISO 281". The code already knew the distinction the metadata
did not: `BallBearing.razor` carries a comment correcting the symbol from `L_nah` to
`L_na` precisely because the former would imply a₁ *and* a_ISO.

Both are `IsVerified = false` now, each with its own simplifications named in the comment
beside the flag — the 15° angular contact series using one catalogue e/X/Y pair across the
whole i·F_a/C₀ range, a matched pair's *life* running one bearing under the whole load
(its static side does use the pair's X₀/Y₀ and 2·C₀), and the tapered pair's induced
0,5·F_r/Y that this module does not resolve. All three are stated on the page already;
the flag and the description now agree with the page.

**BR-10 — the rounding rule is explicit now.** `0,5·F_r/Y = 1562,5` printed as 1562 under
`F0`'s round-half-to-even while the worked example says 1 563. The figure is a lower
*bound* — "an axial load below it is not physically possible" — so rounding the midpoint
down understates it; it is `MidpointRounding.AwayFromZero` now, which also makes the page
and the example agree. One newton, two places, and the kind of difference that makes a
reader doubt the rest.

**Still open from that report:** BR-06/BR-07/BR-09 (the cross-module accessibility trio)
and **BR-08**, which is new and wider than the bearings: the `@media (max-width: 760px)`
rule in `modern-icons.css` gives `.results-table` `display: block; overflow-x: auto` with
no `tabindex`, so on a phone every calculator's result tables are scrollable regions a
keyboard cannot reach. Its suggested PDF text assertions are not in place either.

### **The gear re-test (30 Nov – 5 Dec 2026) — validity reaches the verdict**

Fourth external report, the two gear routes on the `5123e7c` build. Its engineering numbers all
reproduce (the gear engine had not changed since), and of its fourteen findings five had already
been closed by `ee3679d` (D-02 refused Calculate, D-05 names, D-07 drawer, D-08 alert wrapping,
the unit half of D-06). **D-04 did not reproduce even on its own build**: every gear table was
already `display: block; overflow-x: auto` at 760 px; the `overflow-x: visible` it measured was
the table's *parent*. What held, and was fixed:

- **D-01 — a share key that is read but never written.** `ApplyShareState` restored `mps`
  (micropitting load stage) and `lgfp` (direct λ_GFP) and `BuildShareState` had never written
  them, so a link with stage 5 / λ_GFP 0,05 (S_λ 3,15) reopened at stage 10 / 0 (S_λ 1,09).
  **The reader existing is exactly what made it look done.** `Tests/ShareStateTests.cs` now scans
  every page and fails on any key read without being written; gear-pair was the only one.
  It cannot see a field that is neither written nor read — the roller bearing's e/Y/Y₀ were that.
- **D-03/D-11 — validity limits reach the verdict.** `GearPairEngine.OutsideValidatedRange`
  collects, one phrase each: |β| > 30°, α_wn outside 15–25°, ε_α > 2,5 (the ISO 6336-1:2019
  scope), Σx outside −0,5…2,0 (Eq. 82 — checked even with K_V entered, because c′ also feeds
  K_Hβ and K_Hα), q_s outside 1…8 on either gear (Eq. 36, only where the form evaluated), and
  K_V in the main resonance or intermediate range when it is calculated. They are **not
  failures**: the verdict goes amber, not red, says the result is outside the validated range
  and asks for confirmation by experience or Method A. `ValiditySentence()` is appended to the
  marginal and low-ε_α bands too, so no band below the safety-factor failures can hide it. The
  amber band no longer says "meet ISO 6336"; it says "meet the required minima".
  - The 45° hard refusal stays; 30–45° is now calculated *and* labelled.
  - α_wn is `atan(tan α_wt · cos β_b)` — the scope is stated in the *working normal* angle, so a
    profile-shifted spur pair at α_n 20° can cross 25° on its own (a 47 mm centre distance on the
    default teeth does).
- **D-12** — a rim-only failure now reads "FAIL — outside the validity of the ISO 6336-3 root
  model", not "the geometry is not workable" followed by "the contact geometry itself is sound".
- **D-13** — "-+0.0 %". `+0.0;-0.0` takes the sign from the negative section and, because the
  value rounds to zero, the digits from the positive one. `WorkingForceDifference()` rounds first.
- **D-14** — Design Assessment's S_F,min / S_H,min are gated like the safety table above them.
- **D-09, the part that was real.** gear-pair's 17 `.note-box` divs — the Scope statement, the
  working-force note, the shaft and contact-pattern assumptions — matched none of the PDF
  walker's selectors, so none reached the report. `.note-box` is in `BLOCK_SELECTOR` and in the
  owner filter now. The report also had no module name: page 1 now carries the page's own `h1`
  and its subtitle under the header, on every module. `ζ`, `′` (K′, c′), the hair space and the
  combining macron of s̄ were printing `?`; they are mapped. `pdfGenerator.js?v=4`. Still not
  done: a compiled input summary (the result tables carry the geometry but not every loading
  input), and a tagged PDF, which jsPDF cannot produce.
- **D-06** — `.nav-build` was `rgba(255,255,255,0.4)` on #2B3550, 3,33:1, and three reports
  measured it. 0,6 composites to #AAAEB9, 5,49:1. `app.css` and `modern-icons.css` → `?v=23`
  together.
- **D-10** — both worked examples were from an older engine (gear-pair's scuffing 245 K / S_B
  8,64 against 301 K / 10,24). Re-read off the page; internal-gear's was rewritten for the new
  default pair and now explains the Σx window.

Verified in a browser, not just by tests: the share round trip reproduces S_λ 3,15 on the
recipient's side; the old internal pair, profile B and β = 40° each produce the amber band with
the right phrases; a = 50 on the external page shows "— geometry invalid" in Design Assessment;
the PDF text of both gear pages contains the module title, the Scope note and the working-force
note, and its only `?` is a real question mark.

### **The single bolt re-test (4–5 Dec 2026) — inputs that reached nothing**

Fifth external report, single bolt on the `127334c`-era build. Twenty-one findings; the
engineering arithmetic it checked independently (σ_a, A_s, Φ_n, the worked example) all
reproduced. What held, and was fixed — **seven of them were inputs that the page offered and
the engine never read**, the pattern the Nov 2026 review already named:

- **SB-01 — the yield utilization field was dead.** The engine used a literal 0,90 in three
  places. `SingleBoltInput.YieldUtilization` (fraction, 0,5–1,0) now sets F_M,zul, the F09
  target and the preload-capacity warning, and the scenario text and the utilization row
  colours follow it. `F_M,zul` is linear in ν — `YieldUtilizationSetsThePreloadCapacity`.
- **SB-02 — the custom washer was shown and the standard one calculated.** Six places
  re-fetched `GetWasherBySize`; every one goes through `ActiveWasher()` now. 13/40/3 on the
  worked example: 30,7 MPa on the part, where the standard 24 mm washer gives 115.
- **SB-03 — DIN 912 was calculated with the hex head.** The page's own list switched on the
  standard; the engine's `GetBoltBySize` did not. `BoltService.GetBolt(standard, size)`.
  The table's `dw` was the head diameter d_k; since Jan 2027 it holds both.
- **SB-04 — the tapped auto-length failed its own check.** The page sized with 1,0/1,5·d and
  counted the tapped body as clamped; the engine checked 0,8/1,5/2,0·d and treated everything
  past l_K as thread. **Decision (user, Dec 2026): in a tapped joint the LAST part is the tapped
  body** — out of l_K, out of the plate compliance (VDI 2230 ESV), engagement = L − l_K capped
  by the body's thickness. One `MinEngagementFactor` / `RequiredTappedLength` serves the engine
  and the page's gear button, so they cannot disagree again. A body thinner than m_min is an
  error ("no bolt length can make up for that"); a single-row tapped joint is refused.
- **SB-05 — a moment with no D_A was a warning beside four green factors.** The page refuses it
  now (D_A must exceed the hole), and the engine, for any other caller, raises an error and sets
  `MomentNotEvaluated`.
- **SB-11 — σ_ASV is an endurance limit.** At or below it: `FatigueEndurance`, life ∞, D = 0,
  whatever the cycle count. Above it: N = 2·10⁶(σ_ASV/σ_a)⁵, uncapped. The 1e10 cap that
  `FormatCycles` printed as "∞ (Infinite)" — for a *design* life of 10¹² the user had typed —
  is gone; the formatter writes any power of ten.
- **SB-12 / SB-13 — validation.** Hole ≤ d refused (equal leaves no clearance); shank > l_K
  refused and capped in the compliance (a 100 mm shank gave Φ_n 0,056); custom washer d₂ > d₁ ≥ d,
  h > 0 checked in the dialog; the chamfer now takes bearing area (R9's d_ha = max(d_h, d_c),
  also as the washer-on-part inner edge) and may not reach the bearing face's outside.
- **SB-14 — New Calculation built the part rows UNSCALED** (E = 210 for 210 000 N/mm²), so after
  a Clear the parts were a thousand times softer than the bolt and Φ ran to ~1. Not in the
  report; found fixing its Clear finding. `NewPart()` is the one factory now, and Clear resets
  the standard, length, hole, chamfer and custom washer it used to keep.
- **SB-15** — q_F is an input ("Slip Interfaces"); the engine already read it.
- **SB-06 — disclosed, not changed.** The 0,30 washer support-area factor and the 4 % per-interface
  compliance are stated under the compliance table.
- **SB-10 — σ_ASV is VDI 2230 Eq. (5.5/19) since 31 Dec 2026**, `BoltCalculationEngine.EnduranceLimit`, shared with the
  bolt circle: 0,85·(150/d + 45), the same for 8.8 to 12.9. The old step table with class factors was up to 19 % (10.9)
  and 30 % (12.9) too high. Not from VDI and only ever lower: classes below 8.8, and one half above Rz 16 for a cut thread.
  The life above the limit keeps the exponent 5; VDI has 3.
  `IsVerified = false`, description "based on VDI 2230".
- **SB-07 — the PDF walked `.card` only**, and single bolt puts every engine error above the
  first card. `pdfGenerator.js` now walks cards and top-level alerts in document order — all
  modules. Also: table cells collapse whitespace (a multi-line note printed with 20-space gaps),
  and a superscript after `10` or `)` keeps a caret (10¹² was printing "1012"). `?v=5`.
- **SB-16** — `.hint` #888 (3,5:1) → #5f666e; the `#3498db` part numbers, "+ Add Part" and
  section label (3,0–3,2:1) → #2471a3. Gradient-backed text is a false positive in a naive scan.
- **SB-17 — the open nav category stayed focusable inside the CLOSED drawer**, because
  `visibility: visible` on a descendant overrides a hidden ancestor. `inherit`. Both stylesheets
  → `?v=24`. This is a residue of the Nov 2026 accessibility round's own fix.
- **SB-20 / SB-21** — the FAQ's 23,5 µm / 7,6 kN → 33,5 / 8,48; reversing axial loads are
  stated out of scope in the validation message and the content.

**The worked example moved once, on purpose:** the part's bearing annulus now starts at the
13,5 mm hole rather than the washer's 13 mm bore, so the pressure on the part is 115,0 MPa
(was 111,2) and S_p 4,26 (was 4,41). F_M,zul 37,77, S_yield 1,18, S_clamp 1,28 and S_fatigue
8,40 are unchanged. The content's "low" labels on 1,18 / 1,28 were stale against the stated
bands and now read OK.

**Not done:** SB-08 did not reproduce (the tables scroll with `tabindex`, as built in Nov);
SB-09's label pairs were already complete; SB-18's tagged PDF and compiled input summary
is a feature rather than a fix. SB-19's share link was added on 24 Dec 2026.

### **The Dec 2026 maintenance round — everything that did not need a source**

After the single bolt round the open list was swept for every item that could be closed
without a standard or a catalogue. Each was verified in a browser, not only by tests.

- **The PDF header logo is the PNG file's own bytes, fetched at script load.** Every report
  weighed ~2,1 MB, and the cause was jsPDF, not the logo: a canvas always re-encodes with an
  alpha channel, and jsPDF cannot keep an alpha PNG compressed — it splits off the soft mask
  and writes both planes raw, 1200 × 430 × 4 bytes. `logo.png` on disk is RGB without alpha, so
  jsPDF passes its Flate stream straight through. The request used to start only when the
  button was pressed, with a 2 s cut-off, so the same report came out with the logo (2 MB) or
  without it (50 KB) by network timing; it now starts when the script loads and the click waits
  on it. The image carries a fixed alias so every page references one object, and
  `compress: true` deflates the page streams. **Measured: the interference fit's worked example
  is 3 pages and 54 942 bytes, one image object, no SMask, logo present.** The way to check:
  wrap `window.jspdf.jsPDF` so the instance's `save` records `output('arraybuffer').byteLength`
  and counts `/Subtype /Image` in `output()`. `pdfGenerator.js?v=6`.
  **If `logo.png` is ever regenerated with transparency, the 2 MB comes back.** `raster2.py`
  shoots it on a white ground and headless Chrome writes an RGB PNG (`file` says "8-bit/color
  RGB"); keep both, and check that line after regenerating.
- **ISO 286 refusals quote the standard's reason** (interference fit, gear centre distance) —
  see the limits-and-fits section.
- **Gear: `OilTemperatureFromAmbient` defaults to false**, and "Entered directly" is the first
  option. The defaults agree (20 + 50 = 70 = θ_oil,direct), so the flip moved no number, and
  share links always carry `ofa`, so an old link reopens on its own route.
  `TheOilTemperatureIsEnteredByDefaultAndTheFlipMovesNoNumber` pins both.
- **Gear: helix hand is an input** (`HelixHand1`; `HelixHand2` is derived — opposite on an
  external pair, the same in an annulus). Shown only when β ≠ 0, in the form and in Basic
  Geometry; share key `hand` (a link without it keeps Right, which is what the viewer always
  drew); `Build3dParameters` passes `hand1` = ±1. **The viewer's convention, checked rather than
  assumed:** a positive twist rate turns the section by +t about +X as x grows, and `prism()` is
  pure rotations, so +1 is a right-hand helix — the pinion was always drawn right hand. The 3D
  title now prints the pair, e.g. "β=15.0° (LH/RH)". Verified: a left-hand link reopened with
  "Left / Right" in the table and LH/RH in the viewer.
- **Interference fit: one starting state.** A fresh page started from the bare engine — Rz 0 and
  both service temperatures 0 °C under a 20 °C ambient — while New Calculation filled in a
  50 / 40 / 80 joint with Rz 4/6 and 20 °C. So the same typed dimensions gave one answer on
  first load and another after a Clear (no smoothing loss on one; a 20 K cool-down on the
  other, which matters whenever the two α differ). `SetDefaultValues()` is now the one state for
  both, assigned before the first await (the restore race), with the dimensions blank like the
  other three shaft-hub pages. The blank form no longer raises a tolerance warning for d = 0.
  This closes SH-06.
- **Key connection's DIN 6892 claim narrowed**, `IsVerified = false` — see the parallel key
  section.
- **Home page standard badges**: `#1976d2` on `#e3f2fd` measured 4,03:1 for 11 px text;
  `#1565c0` is 5,03:1. Both stylesheets → `?v=25` together.
- **The module status table was stale**: it called four modules "missing GetSafetyRowClass".
  Three colour inline with thresholds deliberately different from 1,0/1,5, and moment of inertia
  has no safety factor. Corrected above rather than "fixed" by adding a uniform helper.

**Not done, because each needs a source or a decision:** the bearing catalogue row of
NU314, js rounding (ISO 286-2), DIN 6885 above 130 mm and
its length series, and the spring/bearing/disc standards listed under "Still waiting on
sources". Features still open: 3D quality, a compiled input summary in the
PDF.

### **The moment of inertia re-test (5–7 Dec 2026)**

Sixth external report, `/moment-of-inertia` on the deployed `2026.11.16` build. Its section
arithmetic all reproduces (rectangle, I-beam, C, T, L, both hollow shapes, rv on the angle, St
Venant and Bredt I_t). Of fifteen findings, four did not hold: MI-08 (a refused Calculate *does*
leave the results — the Nov 2026 rule), MI-09 (already fixed in `0e339fa`, not deployed when it
was tested), MI-14 (the 2 MB PDF — the logo fix above) and MI-07 (by design). What held:

- **MI-01 — Clear left the material select on the last pick and the engine on steel.** Choose
  AlMgSi1, press New Calculation: the form still said AlMgSi1 / 2700 kg/m³ and the result was
  computed at 7850 (117,750 kg/m on the report's case). `ClearForm` rebuilt the engine and never
  touched `selectedMaterialIndex`. Both now go through `DefaultMaterialIndex` and
  `OnMaterialChanged()`, on first load as well as on Clear, so the select, the density note and
  `engine.Density` come from one place. **A select bound to a page field and an engine property
  fed from it are two states; resetting one is not resetting the other.**
- **MI-04 — the Nov 2026 labelling round left a duplicate id here, and claimed 0.** Every
  dimension input was rendered by one helper, and the labelling script turned its
  `@((MarkupString)label)` into the literal id `markupstring-label` — so all the dimension
  fields shared one id, and "Height (h)" was announced as "Width (b)". `DimensionId(label)` now
  slugs each label to `dim-…`. Even the default rectangle has two such fields, so the 0 that
  round recorded cannot have been measured on this page. A runtime duplicate-id scan across
  every calculator is part of verifying a form change now, not a grep.
- **MI-06 — a failed or slow PDF left the button stuck on "Generating PDF…".** `isSavingPdf`
  was reset only on the success path. A `finally` resets it now on all six pages that carry the
  flag (moment of inertia, both bearings, compression and extension spring, taper fit).
- **MI-03 — the formulas never reached the PDF.** `.formula` matched none of the walker's
  selectors. It is in `BLOCK_SELECTOR` and drawn by `drawFormula`, which **keeps a caret on an
  exponent** (`Ix = (b x h^3) / 12`, not `h3`, which reads as a variable). Table units stay flat
  (`mm4`), which is the convention there. ȳ (U+0233) is mapped; it printed `?`.
  `pdfGenerator.js?v=8`.
- **MI-05 — 1e308 was a valid width.** It passed `> 0`, and the page showed Infinity for A and
  every I and NaN for the radii. Dimensions must now be finite and between `MinDimension`
  (0,001 mm) and `MaxDimension` (10 000 mm), the length finite and at most 1 km, the density
  finite. The bounds are chosen so that anything accepted gives a finite answer, and
  `EverythingAcceptedGivesFiniteResults` checks every public double at both ends.
- **MI-11 — "I_v governs bending" was too broad.** I_v is the stiffness in the weakest
  direction; the stress in unsymmetric bending needs the load on both principal axes, I_u and
  I_v together, and each fibre's distance from the rotated axes, and the W_x/W_y on the page
  are about X/Y. The alert says that now and says this calculator does not take a load
  direction. r_v for buckling was right and stays.
- **MI-12 — "Centroid X/Y (from origin)" read 0,00 on every shape**, because the engine moves
  the origin to the centroid. It is now the centroid from the section's left and bottom edges —
  the web back of a channel, the heel of an angle — which are the engine's
  `DistanceToLeftFiber` / `DistanceToBottomFiber`. 100×100×12 angle: 29,40 mm, worked by hand.
- **MI-13 — "1 times smaller".** The I_p/I_t ratio was printed `F0`; a solid rectangle's 1,82
  became 2 and a box's 1,2 became 1. It reads `I_p = 1.82 × I_t` now.
- **MI-10** — `.material-info` #6c757d on its tint (4,45:1) → `--gray-600-on-tint` #5f666e.
- **MI-02 — sitewide, the mobile result tables hid the number.** The 760px rule held every cell
  to one line, so a long description pushed the Value column off-screen in every table (on this
  page it started at 211–458px of a 224px box). The description column may wrap now, and on a
  phone the cells lose the desktop 16px side padding and the percentage widths
  (`table.results-table` out-specifies the per-page rules without editing them, so
  `check-table-css.mjs` is unaffected). Measured: at 375px every Value column is fully visible;
  at 320px every one starts in view. Both stylesheets → `?v=27`.
- **MI-15 — sitewide, the shared-link banner survived Back to Input.** Edit the inputs, run
  again, and the visitor's own result still said "Opened from a shared link".
  `openedFromSharedLink = false` in `BackToInput` on all thirteen pages that have the flag.

**Not done:** the report's suggestion of principal-axis section moduli and a load-direction
input (MI-11's real remedy — a feature), and `VerificationStandards = ["Reference"]`, which names
no source; the formulas are textbook closed forms and Roark's or a steel handbook would be the
honest citation once someone picks one.

### **The spring standards round (Dec 2026)**

The three helical springs against EN 13906-1:2013, -2:2013 and -3:2014, which the user supplied
(`references/`, never committed; the diagrams and tables are not reproduced anywhere in the repo).
Rates, buckling, S_a, k and q already agreed. The strength side did not:

- **A stress and its limit come as a pair.** Part 1 static: UNcorrected τ against 0,56·R_m, and the
  standard states it at the SOLID length; it gives no strength limit for the working position
  (relaxation, not calculated, and the page says so). Part 2 static: uncorrected against 0,45·R_m,
  which is meant to cover the loops too. Part 3 static: 0,70·R_m both ways, with q for an opening
  load only. The corrected stress (k by Bergsträsser, q) belongs to the fatigue checks.
- **Fatigue is a diagram or nothing.** `Services/SpringWire.cs` carries straight lines fitted to the
  standard's diagrams, at or just below them: SH/DH to 10 mm, VDC/VDSiCr to 7, 1.4310 and 1.4568 to
  6, and for torsion DH only, to 4 mm, closing load. They hold for 10⁷ cycles, so the pages say
  "≥ 10⁷" or "< 10⁷" and never another number. **Everything else has no fatigue safety and a
  sentence why** (`FatigueNote`); do not bring the Goodman estimate or the S-N curve back.
  Extension springs get none at all: Part 2 has no generally valid values.
- **R_m follows the diameter for SH and DH** (2220 − 820·log₁₀ d, capped; at or below EN 10270-1's
  minimum). The other grades keep one typical value and the page says to enter the data sheet's.
  No source for their curves was to hand; do not guess them.
- **`rma` in a shared link says whether R_m was typed.** A link without it whose R_m equals the old
  constant is taken as automatic, so old links get the new strength.
- **An automatic value must not be written into its own input.** The initial tension (and the
  allowable stresses) were, so the first one stuck when the wire changed. `InitialTensionInput` is
  what was typed, `InitialTension` what is used. 0 means the most the winding method can give (Part
  2 Eq. 13/14); the automatic coiler is the default because it is the lower one.
- **The hook check is not in EN 13906-2.** Kept as an extra check because it is stricter, and
  labelled so. Without a working position there is no safety factor, and the stresses shown are
  those at the largest force the spring allows.
- S_a is 1,5 times as large for a dynamic load.

`Tests/SpringStandardTests.cs` holds the anchors, including a fatigue safety worked by hand.
**Still open:** CuBe2, 1.4568 and density
constants, English and side hook lengths, the stress in a torsion spring's leg bend, clamped legs
(n_e assumes loose ones), relaxation.

### **The unsafe differences from KISSsoft and the standards (1 Jan 2027)**

Single bolt, ball bearing and interference fit, from the user's comparison note (kept out of the repo). All were on the unsafe side.

- **SV 1 to SV 6 say how far the two load points are from the interface** (VDI 2230 Figure 5.2/9), not "head, nut, middle", and
  all six are offered for a tapped hole too. It could not reach SV 1 before: n 0,42 for 0,70. SV reaches nothing but n.
- **n typed by hand starts at the table's largest value for the type**, not at 0, which gave the bolt no share of the load.
- **The head turns on its own bearing face, also with a washer**: D_Km = (d_w + washer bore)/2. The torque was about 8 % too high.
- **A socket head has `dk` (outside) and `dw` (ISO 4762, smaller).** Calculate with `dw`, draw with `HeadDiameter`. M18, M22 and M27 are
  not in the standard's table and are estimates.
- **α_A: 1,7 for a torque wrench** (VDI Example B1; 1,6 was the bottom of the range), hydraulic 1,2 to 1,6 by clamp length. The bolt circle
  page finds a method by its typical value, so no two may be equal; a test checks it.
- **Surface pressure: C45 710, 16MnCr5 1010 MPa**, from VDI 2230:2015 Table A9 by strength. The 2003 edition has other numbers; the
  2015 ones agree with the library for S235, S355 and 42CrMo4.
- **Eight deep groove rows held the values of the bearing below them** (6801 to 6805, 6906, 6910, 6016). All 91 were compared with the
  NACHI catalogue. `BearingTests` also checks that C0 grows with the bore in each series, which a shifted row breaks.
- **Shrink temperatures take the whole interference plus d/1000.** The roughness is flattened only when the parts grip, so it does not
  come off here as it does for the press-in force. Cooling uses 8,5/11,5 of the expansion, KISSsoft's ratio for steel.
- The bolt circle's example got a smaller load (1400 Nm), because at α_A 1,7 the old one no longer passed.
- **F_M,zul is that of VDI 2230 Table A1** (it was 9 to 17 % too low). The torsion of tightening is plastic and on the stress diameter,
  π·d_S³/12 (`TorsionRatio`), and R_p0.2 is 940 for 10.9, 1100 for 12.9 and 660 for 8.8 above M16 (`BoltService.YieldStrength`).
  A test holds 14 values of the table, another that the bolt circle page gives the same force.
- **With the higher preload came the check it needs, yielding in service** (R8): F_M,zul plus the service load, with half the torsion,
  elastic (π·d_S³/16). Not for methods that tighten past yield.
- **The surface pressure is judged at the preload the joint needs, F_M,max.** VDI takes F_M,zul, which is higher.
- **Left alone, all on the safe side:** pressure limits of cast iron, stainless and aluminium, settling amounts, the life exponent, and
  900 MPa for 10.9 on the clamp connection.

### **The accessibility round (29–30 Nov 2026)**

The four findings all three external reports shared, done in one pass. Each was
measured before and after in a real browser rather than taken on trust.

**Every form control has an accessible name, and the visible text is what gives it
one.** 304 label/control pairs across 26 pages got a unique `id` and a matching
`for`, generated from the label's own text (`<label for="key-width-b">Key Width
(b)</label>`). It was scripted, with the script printing anything it would have had to
guess at instead of guessing — 6 cases, all of them genuine group headings rather than
labels, which is how the real exceptions surfaced:

- **A label above a row of repeated controls can only ever be a heading.** Single
  bolt's "Clamped Parts" had `id="clamped-parts"` on an input inside a `@for`, so two
  parts meant two elements with the same id. It is a `.form-group-heading` span now, and
  each control in the row names itself with its row number
  (`aria-label="Clamped part 2 material"`). **Nothing in the source shows this**: the
  duplicate exists only at runtime, which is why the check that found it was a browser
  pass counting duplicate ids, not a grep.
- **A `<label>` that wraps only an input and a decorative span gives no name at all.**
  The compression spring's shot-peening toggle is `<label class="toggle-switch">` around
  a checkbox and a `.toggle-slider`; the visible "Shot Peening" above it is a heading for
  the row. It carries `aria-label` now. The washer checkboxes next to it were already
  fine, because their labels wrap a `<span>` with text in it.
- **The second box of a two-box field cannot be reached by `for`.** 18 of them on
  gear-pair share one visible label ("A_sne1 / A_sni1", "min / max", "Ambient / Rise"),
  so each second box carries an `aria-label` written out by hand. A first attempt
  generated those names from the label text by splitting on the slash, and it produced
  "Micropitting Resistance 90" — the slash in *FZG GF-C 8,3/90* is part of a test name,
  not a field separator. **Do not infer a field pair from a slash.**

The measurement that matters: every calculator reports 0 controls without a name, 0
duplicate ids and 0 controls with more than one label. **(Not quite — moment of inertia's
dimension fields all shared the id `markupstring-label` until Dec 2026; see its re-test.)** `label`, `select-name` and
`form-field-multiple-labels` are the three rules this closes.

**The closed mobile drawer is `visibility: hidden`, not merely moved.** `transform:
translateX(-100%)` leaves every link in the tab order, so a keyboard user tabbed from
the menu button into the off-screen logo and then through the whole navigation with the
focus ring nowhere on screen. `visibility` takes a subtree out of the tab order, and —
unlike `inert` — it can live inside `@media (max-width: 768px)`, so the always-visible
desktop sidebar is untouched. That matters: `inert` on the nav keyed off the open flag
would have disabled navigation on every desktop, where the drawer is never "open".
It is transitioned `visibility 0s linear 0.3s` closing and `0s` opening, so the drawer
still animates both ways. Same mechanism the nav category panels already used.

`shell.js` supplies the two halves CSS cannot: focus moves into the drawer when it
opens, Escape closes it, and focus returns to the toggle when it closes — but only if
focus is still inside the drawer, because a visitor who clicked the backdrop or followed
a link has moved on. Escape is handled by **clicking the toggle button** rather than
calling back into .NET: the button already owns the state, so one path sets it and the
re-render reports the new value back. `MainLayout` makes that call from
`OnAfterRenderAsync`, not from `ToggleNav` — a `visibility: hidden` element cannot take
focus, so calling it before the render would focus nothing.

**Overflowing result tables are reachable from a keyboard.** The `.results-table` rule for windows up to
960px that makes the table its own scroll box is what keeps the page from
going sideways on a phone, but a scrollable region with nothing focusable in it cannot be
scrolled without a pointer. `mekanikaTagScrollableTables` adds `tabindex="0"` and an
`aria-label` taken from the card header — and **only to tables that actually overflow**,
so nothing gains a tab stop on a desktop where everything fits (measured: 7 of 7 tagged
at 360 px, 0 of 7 at 1024 px). It runs from `ScrollToResults`, which already fires
exactly when a results view appears, and again on resize. No `role="region"`: that would
stop the element being a table to a screen reader, which costs more than the label gains.

**`--gray-600-on-tint` (#5f666e) is the same grey, dark enough for a tinted
background.** #6c757d is 4,69:1 on white — fine — but 4,45:1 on the #f8f9fa of an
input-group unit and 4,10:1 on the #edf0f4 of a reference card. The new one measures
5,81 / 5,52 / 5,09 on those three. It is **not** a blanket replacement: `--gray-600`
is still correct on white, and the rule is "use the tinted variant when the text sits
on a tint".

**Three `?v=` query strings had to move, and two of them are a pair.** `css/app.css`
and `css/modern-icons.css` went 21 → 22 *together* — this repo has a record of one
being bumped without the other — and `js/shell.js` 2 → 3. Without them a returning
visitor keeps the old CSS and the old `mekanikaTagScrollableTables`, i.e. exactly the
bugs just fixed. **The dev server hides this**: it served a cached `index.html` for
several rounds, and two "the fix did not take" measurements were really one stale
document. The tell is reading the live `<link>`/`<script>` tags, and the cure when
testing is a cache-busting query on the PAGE (`/compression-spring?cb=1`), because it is
the document that carries the version numbers.

### **The build stamp, and the Nov 2026 external QA report**

**Every deployed build is stamped, and the stamp is generated.** The deploy workflow passes
`-p:BuildStamp=<date>-<short sha>` to `dotnet publish`; the `StampBuildInfo` target in
`MechanicalCalculatorWeb.csproj` writes it into a compiled constant (`BuildInfo.Stamp`), and
`Services/AppVersion.cs` is what the app reads. A build with no stamp says `dev`, and
`-p:RequireBuildStamp=true` makes the *build* fail rather than let a deploy go out saying so.

It reaches four places: the footer of every PDF report, the sidebar under the About / Contact
/ Privacy links, a short section on the About page explaining why it is worth knowing, and
the cache key on the reference content files.

- **Why it is not a hand-maintained semver.** This repo has two records of a hand-kept number
  drifting: the paired `?v=` query strings on the two stylesheets, where one was bumped and the
  other was not and a returning visitor got a broken modal; and the `.results-table` column
  rules duplicated across eleven pages. A third number to remember on every deploy would be
  the same trap. A short SHA written by the runner cannot be forgotten, and it maps a saved
  report back to a commit.
- **Why a const and not an assembly attribute.** A const survives trimming with nothing to
  configure, and it is readable during host startup — which is when `Program.cs` hands it to
  the page, before the first render.
- **Why the report carries it at all.** These engines' results change between deploys. The
  November 2026 rounds moved the taper fit's three axial forces, the single bolt's slip safety
  factor and the ball bearing's static safety for a matched pair. A PDF is the one copy of a
  result that outlives the session, and share links deliberately re-run the *current* engine
  rather than storing numbers — so without the stamp there is nothing tying a result to the
  arithmetic that produced it.
- **`content/<module>.html?v=<stamp>`** closes a real ten-minute window: Pages serves those
  files with `max-age=600`, so right after a deploy a returning visitor could read the previous
  build's worked example beside this build's results. That is exactly what happened to
  taper-fit's assembly and extraction forces.
- **`js/shell.js` is loaded WITHOUT `defer`,** because `mekanikaSetBuildStamp` has to exist by
  the time Blazor's startup code runs. `pdfGenerator.js` is deferred and reads the value later,
  so it only ever sees a stamp that is already set. Both interop calls are in try/catch: the
  stamp is an aid to tracing a result, not part of one, and must never stop the app booting or
  throw out of a render.

**Calculate scrolls to the top of the results, and the scroll is INSTANT.**
`Shared/ScrollToResults.razor` renders nothing and sits at the top of each results branch in
all thirteen calculator components; `OnAfterRenderAsync(firstRender: true)` fires exactly when
the results view appears, because Blazor disposes the `@if` branch that went away and builds
the new one — including on a restored share link and on every Back to Input → Calculate again.
Putting it in the markup rather than in each `Calculate()` keeps a JS interop failure out of
the calculation path.

**Do not change it back to `behavior: 'smooth'`.** Both were measured. A smooth scroll is an
animation that competes with the layout: the results are far taller than the form, and
Chrome's scroll anchoring dragged the position back down mid-flight — the page finished at
y = 3966 having started at 1533, i.e. further from the top than before. In the embedded browser
pane the smooth request was dropped altogether and the page never moved, while the instant
scroll landed every time. The helper also fires again after two animation frames, so a layout
that settles late cannot leave the reader half way down.

**`/privacy` has a static page now.** It was the one public route still answering HTTP 404 on
Pages, because the generator's route list is `sitemap.xml` and the page was not in it. The fix
used the mechanism already here — a `Category = "Information"` entry in
`ModuleMetadataService`, which `GetAllModules()` filters out, so the route carries title,
description and canonical without becoming a calculator card on the home page. The generator
deliberately hard-errors on a sitemap URL with no metadata, so **the sitemap entry and the
metadata entry have to be added together**. `/login`, `/account`, `/my-calculations` and
`/auth/callback` still 404 by design, and `404.html`'s `noindex` is correct for exactly those.

**Wide-table headers do not wrap.** `.table-container th` and `.table-responsive th` carry
`white-space: nowrap`. The containers already scrolled, but the header cells were free to wrap,
so on a phone the Materials header stacked "Surface Pressure (MPa)" and ran 85px tall before
the table ever offered to scroll — and a wrapped header hides that the scroll is there. The
data cells still wrap, because a long material name should break.

**The external QA report (16 Nov 2026) — what it was worth.** A different AI tool was asked to
audit the live site and produced a report headlined "13 modules, 100 % accurate, 0.00 %
deviation" with two critical findings. It is in the user's Downloads, not the repo. Both
critical findings were measured and **neither held**:

- **Mobile sidebar overflow at 375px: does not reproduce.** Measured on the live site at a true
  375×812: `.sidebar` is `position: fixed` at `translateX(-300px)`, `.main-content` starts at
  x = 0 with `margin-left: 0`, the hamburger is visible, and `documentElement.scrollWidth` is
  375 — no horizontal overflow; with the drawer open the transform is `translateX(0)` and the
  backdrop shows. The report's own numbers give it away: sidebar 300 + content 547 = **847**,
  which is the desktop layout at an ~847px viewport, so the emulation was never applied. The
  CSS it recommends is what `app.css` has had at `@media (max-width: 768px)` all along.
- **HTTP 404 on all subroutes: mostly wrong, and the remedy it recommends shipped in Aug 2026.**
  Measured: `/` 200, `/about` 301→200, `/about/` 200, `/contact/` 200, `/interference-fit`
  301→200, `/interference-fit/` 200, `/gear-pair/` 200, `/materials/` 200. Only `/privacy` and
  `/login` returned 404, and `/privacy` is now fixed (above).

**Three of its module rows disagree with the live site while claiming 0.00 % deviation**, which
is the part worth remembering about reports like this:

| module | report's "site output" | measured on the live site |
|---|---|---|
| parallel key, d 40, 12×8, l 50, 500 Nm | p 85,4 / 199,4 MPa | **131,6 / 219,3 MPa** |
| clamp connection, d 40, D_a 70, L 50, 2×M8, 25 Nm | F_M 16,48 kN · p 16,48 MPa · T 217,5 Nm | **18 262 N · 21,5 MPa (33,7 max) · 333,3 Nm** |
| taper fit | p derived from an applied axial force | the page derives p from the axial displacement Δs and D_a — neither appears in its input list |

Its key-connection hand calculation uses (h − t₂) for the shaft and t₂ for the hub; the page
uses t₁ and (h − t₁), the latter being a deliberate Nov 2026 correction. Two of its own
arithmetic chains do not reproduce from its own stated inputs either: the interference fit's
`T = π d L p µ d/2` gives ~1822 Nm with the stated µ = 0,15, not the 2430 it reports (2430 needs
µ = 0,20), and its table and its detail section state different inputs for the same result
(d 50 / D_a 80 / L 40 / E 206 against d 50 / D 100 / L 60 / E 210 000). The taper figure of
28,53 MPa does not follow from its own formula either, which gives 14,04.

**So: a report that agrees with the page in the places where a number is prominent on screen,
and quietly substitutes a textbook result elsewhere, produces "0.00 %" everywhere and tells
you nothing.** The modules it matched (extension spring σ_B 576, torsion n_e 8,42 and
D_i 16,89, internal gear 743/721 N, bolt A_s 84,3 and Φ_n 0,1254, gear ε_α 1,635, both
bearings' L10 and S₀) are the ones whose values sit in plain sight. **Do not change an engine
on the strength of an external audit without re-running the inputs on the page first** — the
three real items that came out of this one were all in the interface, not the arithmetic.

### **Tables in the PDF (26 Dec 2026)**

`drawTable` in `pdfGenerator.js` prints a table with its own heading, columns and alignment. It used to press every
table into Description, Symbol, Value and Unit, so the gear reports had gear 2 under "Unit" and lost the unit, the
required value and the verdict. On a following page the heading starts below the logo (`margin.top`). The
browser tests count the short cells of every results table in the PDF and look for anything printed into the page
header.

### **Form layout and input drawings (25 Dec 2026)**

The calculators had drifted apart because each page restyled the shared parts in its own `<style>`
block. Those parts are now styled only in `app.css` and `modern-icons.css`, and
`Tests/LayoutTests.cs` fails when a page does it again.

- **Card order:** geometry, details (tolerances, surface, friction), loading or operation, material last.
  Results: geometry, forces, stresses, safety, recommendation, notes. O-ring, limits and fits,
  tolerance stack-up and the shaft put the result first, on purpose.
- **`.form-grid` decides the columns from the number of cards**, so that no card stands alone in a row: four
  are 2 × 2 (four abreast from 1800 px), five are 3 + 2. A card across the whole row has `.card-wide`.
  The drawing's card has `.card-drawing` and comes second, beside the geometry: five are then 2 + 3, and
  six 2 × 3 below 1600 px, because the text of a drawing shrinks with its card. Below 1000 px there is
  one column.
- **Text:** `.field-note` under a field, `.card-intro` above the fields, `.card-note` under a table,
  `.card-subhead` for a heading inside a card. Every field is 44 px high (the browser tests check it).
- **An alert is a `ModuleIcon` and one `<div>`.** Loose text beside a `<strong>` falls into columns.
- "Load example" stands beside Calculate and Clear. Symbols in labels use `<sub>`; the field's id stays.

**Input drawings** show which dimension is which, next to the fields. Every calculator has one, in
`Shared/*Drawing.razor`; a new calculator needs one too (the browser tests fail on a form without).

- `InputDrawing` is the frame, `DrawingDimension` one dimension with its field's id and a sentence,
  `DrawingMark` a load, an angle or a leader; `HatchPattern` and `Svg` are helpers. `js/shell.js` marks
  the part of the field in use and goes to the field on a click. Nothing to write in JavaScript for a
  new module. Mark in blue, not in orange.
- **Fixed proportions, never to scale**, and the page says so. Values are printed at the symbols. The
  shaft and the tolerance chain are the exceptions: they are drawn from the user's own lengths.
- **The shaft form starts with one empty segment, and the drawing shows only what the visitor has added**, no
  example parts (the user's wish, Dec 2026); the caption explains only what is there. `Services/ShaftOutline.cs`
  gives a segment without a usable length or diameter a dashed stand-in, and the note names what is missing.
  Entered positions do not count that stand-in length (`Along`). Only the drawing uses it, never the engine.
- `Derived` is for a dimension that follows from a field (D_e, D_i from D_m): the field does not mark it.
- **The shaft's sizes always stand in its drawing**, "?" for a missing one. `ShaftSizesDrawing` is one component for
  the form (`Form`: fields, forces, clicks) and the results; `Sketch` on the page draws only the result with the
  governing section. Dimensions shown only while their field was in use were read as missing.
- **Every drawing of the form also stands with the results and goes into the PDF.** A page declares each one
  once, as a `RenderFragment` (`DimensionDrawing`, `TravelDrawing` …), and shows it on the form and under the results
  table it explains, in a `<div>` with its own `.field-note`. Limits and fits, the tolerance chain and the shaft have
  drawings of their own there, to scale (`ShaftSizesDrawing`: lengths, diameters, bores, positions). The
  browser tests fail when the results have fewer drawings than the form, or lettering is covered there. `pdfGenerator.js` paints
  every `svg[role="img"]` in a results card onto a canvas and embeds it as JPEG, never PNG (jsPDF writes
  an alpha channel uncompressed). A CSS property a drawing relies on has to be in `DRAWN_STYLES` there.
- **No text may touch another text or a line.** `Tests/browser/overlaps.mjs` measures it on every form,
  but only with that test's values; try a new drawing with long ones too.
- `Tests/DrawingTests.cs` checks that every field a drawing names exists; the browser tests go through each one.
- Give SVG pattern and clip ids a name of their own per drawing, and use a component once per view.

### **Navigation menu, and the one warm colour (Nov 2026)**

The sidebar is **categorised and collapsible**, to the structure agreed in the Joplin
note ("Kategorili, açılır kapanır navigasyon menüsü"): Shaft & Hub, Bearings, Gears,
Springs, Fasteners, Tolerances, General, Libraries, in that order, with Home above them and
About / Contact / Privacy below. Tolerances came later, with limits-fits.

- **A category must stand out from its modules at first glance** (Dec 2026, the user's
  complaint: the categories were smaller and dimmer than the rows under them). Categories are
  15px, semibold and white, with the icon on a light tile; modules are 14px and dimmer, in the
  sunken panel `.nav-group-well` (`--dark-sunken`). Measured on the ground each sits on:
  12,15:1 and 10,99:1, and 4,79:1 on the active row. The orange stays on the active row's bar
  and the focus ring.
- **Moving a module to another category touches four places**: `NavMenu.razor`, the card on
  `Index.razor`, the list on `About.razor`, and `Category` in `ModuleMetadataService`, which the
  static home page prints as a heading.

- **The category list is a static array in `Shared/NavMenu.razor`, not
  `ModuleMetadataService`.** The service has a `Category` per module but no ordering
  and no short label — the nav says "Parallel Key" where the service says "Parallel
  Key Calculator" — and it carries no non-module rows. Driving the nav from it means
  adding display concerns to a metadata service that the static-page generator also
  reads. Adding a module is two lines in one array; keep it there.
- **The active module's category opens on load**, and `CurrentRoute` strips the query,
  the fragment and any trailing slash before matching. All three matter: a shared
  calculation arrives as `key-connection#s=<payload>`, and the generated static pages
  land on `/key-connection/`. Leave any of them in and the category stays shut on
  exactly the links people send each other.
- **Several categories may be open at once.** Closing the one the visitor just opened
  in order to open another is the thing accordions are disliked for. State lives in a
  `HashSet` on the component, which survives in-app navigation because NavMenu sits in
  MainLayout and is never re-created.
- **A closed panel is `visibility: hidden`, not merely clipped.** The panel animates
  with `grid-template-rows: 0fr → 1fr` so the open height is the content's real
  height; but a 0fr row clips its content without removing it from the tab order, so
  without the visibility rule a keyboard user tabs through a dozen invisible links.
  `visibility` is transitioned alongside the rows: `visible` applies immediately,
  `hidden` waits out the animation.
- **Planned-but-unwritten modules are not listed.** Woodruff, bevel/rack/worm
  gears, power transmission and tolerance analysis were considered as greyed
  "coming soon" rows and rejected: a nav row that cannot be clicked is a dead
  end. The roadmap belongs on the About page. Disc springs were on that list until
  Nov 2026 and are now a real row under Springs.
- **`.nav-account*` moved out of NavMenu's `<style>` block into `app.css`**, for the
  same reason the module reference sections did — shared chrome has no business
  shipping CSS through the component tree. There is no `<style>` block in NavMenu now;
  do not add one back.

**`--signal` (#E07A30, "Şafak") is carried over from the Bengam palette and its scope
is deliberately two things:** the active navigation row's left bar, and the focus
ring. It is the only warm colour on a blue-and-grey site, which is exactly what makes
*where you are* and *where the keyboard is* findable without reading. Spend it on a
third thing and it stops working as a marker — that is the whole argument for the
restriction, not timidity.

Contrast, measured rather than assumed: **4,05:1** on the #2B3550 sidebar and
**3,00:1** on white. Both clear the 3:1 that WCAG asks of a UI component, and neither
clears the 4,5:1 that body text needs. **For orange text on white use `--signal-dark`
(#A9531A, 5,33:1).** The light tone is for rules and rings only.

**The icons are solid shapes in two tones** (`Shared/ModuleIcon.razor`, Dec 2026). The thin
outlines before them closed up at menu size, and the springs and the two bearings looked alike.

- **The body is `currentColor`; the second tone is `<g class="icon-accent">`**, on the part the
  module is about: the key, the ring, the pinion. Its colour is `--icon-accent`, set per ground
  in `modern-icons.css` and for the sidebar in `app.css`. Buttons, tabs and alerts set it to
  `currentColor`, because the blue vanished there (1,52:1 on an active tab). Never orange.
- **A category has a drawing of its own**, not that of its first module: `bearing`, `springs`,
  `nut`, `library`. `gear` is one cog and `gear-pair` is two.
- **Look at a new icon at 22 px beside its neighbours**, on the dark sidebar, on white and on the
  blue gradient.
- **An unknown icon name draws nothing and reports nothing.** The extension spring's page header
  had none for that reason. `Tests/IconTests.cs` fails on such a name.
- **A toothed ring is a real outline, never `stroke-dasharray`.** Dashes on a ring are what a
  bearing is made of, and the first internal gear read as one. The outlines come from
  `docs/design-assets/icons/2026-12-redraw/gears.py`; change the numbers there, not the paths.
  The internal gear has few, large teeth (6 in 12), because more merged into a grey ring below
  26 px, and its pinion sits off centre at the mesh point.

### **The logo, and where it is used (Nov 2026)**

The hand-drawn `logo.png` was **redrawn**, not replaced, as SVG in `wwwroot/brand/`.
Source and the design record: `docs/design-assets/logo/2026-11-redraw/` — `sketch.py`
holds the geometry, `build.py` the variants, `emit2.py` writes the SVGs, `raster2.py`
the PNGs. **Regenerate, never hand-edit the output in `wwwroot/brand/`.**

A geometric monoline identity was proposed first and **rejected**
(`docs/design-assets/logo/2026-11-proposal/`). It fixed the legibility and threw away
the technical-drawing character that made the logo Mekanika's. Read that folder's
README before proposing anything like it again.

**The original goes faint for a structural reason, not a line-weight one.** Its
letters are an *outline with fine 45° hatching inside*, so they are mostly
background; at 200px the hatch fills in to grey while the outline thins to a
hairline and no mass is left. The redraw **swaps the figure and ground of the
hatch**: the letters are solid and the hatch is cut *out* of them in the background
colour. Large, you still read a hatched section; small, the hatch closes up and you
get a solid bold wordmark. Do not "simplify" this back to a hatch-on-outline fill.

**MEKANIKA has no curved letter**, so each one is a polygon on a 0–100 cap height
with a 20-unit stem — no typeface, nothing to outline, no webfont to fail. The A's
counter is derived from the leg geometry (inner edges parallel to the outer, offset
22 horizontally, meeting at y = 33.3); eyeballed, it came out a 12-unit slit.

**Hatch pitch is 12 with a 3.0 cut**, chosen against 11/2.8, 13/3.2, 14/4.0 and
16/4.4 — at 16 the letters go stripey and lose mass, which is the original's failure
mode returning.

**Annotations carry a background-coloured halo and the draw order is dimensions →
annotations → letters.** A real drawing interrupts a dimension line behind a part in
front of it; without the halo the orange lines ran straight through the gear teeth
and read as a mistake rather than as depth.

**Four shapes, and the size each is for:** `wordmark*` (sidebar, 200px — below about
240px the dimension lines are two hairlines that crowd the word), `logo*` (the
pre-boot loading screen and the PDF header), `logo-full*` (the home page hero at
400px, the share card, print — gears, ruler, compass, rotation arrows need real
width), `mark*` (square uses).

**The hero is wider than the other placements on purpose.** The full drawing spends
the outer fifth of its width on the apparatus, so at the same pixel width its
wordmark is smaller than `logo*`'s — 400px there against 300px before.

**Nothing in the drawing is painted in the background colour.** It sits on the navy
sidebar, on white, and on the hero's blue gradient, so any shape that assumes a
ground is a bug waiting for the next placement. Two things were that bug:

- **A dimension line passing behind a gear is removed by a `<mask>`, not covered by
  a disc in the paper colour.** The painted version only disappears where the
  background happens to match; dropped on the blue hero it showed four navy blobs
  behind the gears, ruler and compass. `_ANN` in `build.py` drives both the part and
  the hole it punches, so the two cannot drift apart.
- **The hatch cut is transparent, not a stripe painted in the paper colour.** Same
  failure: white letters with navy stripes on the blue hero. On the sidebar and on
  white the transparent version is pixel-identical, so there was nothing to trade.

- **`-on-dark` is a different file, not a filter.** `.sidebar-logo` and `.hero-logo`
  used to carry `filter: brightness(0) invert(1)`, which is why the old logo could
  never hold a second colour. Both filters are gone, and so are `.hero-logo`'s
  negative margins — they only existed to claw back whitespace baked into the PNG.
  Do not reintroduce either; pick the right file instead.
- **Every `<img>` carries `width`/`height` matching its file's aspect** (wordmark
  5.723:1 in the sidebar, logo 2.897:1 in the hero), so the box is reserved before
  the SVG arrives. Change the geometry and those four attribute pairs change with it
  (NavMenu, Index, index.html, and the generator's own copy of the loading screen) —
  `emit2.py` prints the aspects and the pixel heights for 200 and 300 wide.
- **Three rasters exist because three consumers cannot take SVG**: `brand/og.png`
  (1200×630 — share cards used to point at `logo.png` and every network cropped it to
  its own aspect), `brand/apple-touch-icon.png` (iOS composites transparency onto
  black, so it ships with its own ground), and `wwwroot/logo.png`, which stays only
  because `pdfGenerator.js` loads it for the report header. `raster2.py` shoots all
  three with headless Chrome from the same SVGs; it passes `--disable-lcd-text`,
  because the CSS `-webkit-font-smoothing` property is ignored there and subpixel
  antialiasing fringes the share card's caption in red and blue.
- **`brand/favicon.svg` carries its own `prefers-color-scheme` switch**, because the
  tab strip is the one surface whose background cannot be known. Safari ignores the
  media query and gets the light rule, which is the safe one. **Its M is solid while
  everything else is hatched**: at 16px the knocked-out hatch lines are sub-pixel and
  turn the letter into grey noise. The two files differ on purpose.
- **The iOS icon ships without the mark's plate.** iOS supplies the ground and masks
  the corners itself, so a rounded plate inside a square gives a plate-on-plate look.

**Four places still name the OG image** and must stay in step: `wwwroot/index.html`,
`tools/generate-static-pages.mjs` (`image`), and the `OgImage`/`TwitterImage` pairs
in ten page components.

### **Related Calculators Feature**

```razor
<!-- Create: Shared/RelatedCalculators.razor -->
@inject NavigationManager NavigationManager

<div class="card" style="margin-top: 24px; background: linear-gradient(135deg, #667eea 0%, #764ba2 100%);">
    <div class="card-header" style="color: white; border-color: rgba(255,255,255,0.2);">
        <span>🔗</span>
        <h2 style="color: white;">Related Calculators</h2>
    </div>
    <div class="modules-grid" style="grid-template-columns: repeat(auto-fit, minmax(250px, 1fr));">
        @foreach (var module in RelatedModules)
        {
            <a href="@module.Url" class="module-card" style="background: white;">
                <div class="icon">@module.Icon</div>
                <h3>@module.Name</h3>
                <p style="font-size: 12px; color: #666;">@module.ShortDescription</p>
                <span class="badge">@module.Standard</span>
            </a>
        }
    </div>
</div>

@code {
    [Parameter] public string CurrentModule { get; set; } = "";

    private List<RelatedModule> RelatedModules => GetRelatedModules(CurrentModule);

    private List<RelatedModule> GetRelatedModules(string currentModule)
    {
        // Define relationships
        var relationships = new Dictionary<string, List<string>>
        {
            ["interference-fit"] = new() { "taper-fit", "key-connection", "clamp-connection" },
            ["taper-fit"] = new() { "interference-fit", "key-connection" },
            ["key-connection"] = new() { "interference-fit", "taper-fit", "single-bolt" },
            ["single-bolt"] = new() { "key-connection", "clamp-connection" },
            ["ball-bearing"] = new() { "roller-bearing", "tapered-roller-bearing" },
            ["roller-bearing"] = new() { "ball-bearing", "tapered-roller-bearing" },
            // ... add more relationships
        };

        if (!relationships.ContainsKey(currentModule))
            return new List<RelatedModule>();

        return relationships[currentModule]
            .Select(url => ModuleDatabase.GetModule(url))
            .Where(m => m != null)
            .Take(3)
            .ToList();
    }
}

public class RelatedModule
{
    public string Name { get; set; }
    public string Url { get; set; }
    public string Icon { get; set; }
    public string ShortDescription { get; set; }
    public string Standard { get; set; }
}
```

### **3-Month Action Plan**

**Month 1: Foundation & Quality**
```
Week 1:
✅ Setup email addresses (Zoho Mail)
✅ Migrate to GA4
✅ Add SEO meta tags (all pages)
✅ Verify top 3 modules
✅ Create YouTube channel

Week 2:
✅ Update 5 modules to KeyConnection format
✅ Add verification badges
✅ Implement enhanced event tracking
✅ Create sitemap.xml

Week 3:
✅ Produce channel trailer video
✅ Produce first 3 tutorial videos
✅ Add Related Calculators component
✅ Update remaining modules

Week 4:
✅ Launch YouTube channel
✅ Add structured data (Schema.org)
✅ Performance optimization (lazy loading)
✅ Carbon Ads implementation
```

**Month 2: Content & Growth**
```
Week 1-2:
✅ Publish 2 tutorial videos/week
✅ Start blog section (SEO content)
✅ Reddit/forum outreach campaign
✅ LinkedIn professional network

Week 3-4:
✅ Complete all tutorial videos
✅ Email newsletter setup
✅ Community features (ratings)
✅ User testimonials collection
```

**Month 3: Monetization & Scale**
```
Week 1-2:
✅ Freemium model implementation
✅ Payment integration (Stripe)
✅ User accounts system
✅ Calculation history feature

Week 3-4:
✅ B2B outreach campaign
✅ API access (beta)
✅ Advanced features (batch calc)
✅ Affiliate partnerships
```

**Target Metrics (End of Month 3):**
```
Conservative:
- 500 users/month
- 5,000 events/month
- 25+ YouTube subscribers
- 10+ backlinks
- $50/month revenue

Aggressive:
- 1,000 users/month
- 10,000 events/month
- 100+ YouTube subscribers
- 25+ backlinks
- $200/month revenue
```

---

**Last Updated:** 2027-01-01
**Template Version:** 3.37 (the unsafe differences on single bolt, ball bearing and interference fit)
**Standard Format:** `Pages/KeyConnection.razor` + `Services/KeyConnectionEngine.cs`
**Contact:** contact@mekanika.org
**YouTube:** youtube@mekanika.org

---

## Quick Checklist for New Modules

When creating or updating a module, verify:

- [ ] Two-phase interface (Input → Results with navigation buttons)
- [ ] Four input cards with proper icons (📏 Geometry, 📐 Dimensions, ⚡ Loading, 🧱 Materials)
- [ ] Results organized in 5 cards: Geometry, Forces, Stresses, Safety Factors, Design Recommendation
- [ ] All tables use `.results-table` class with 4-column structure
- [ ] Important values use `.highlight` class
- [ ] Safety factor rows use color coding (danger/warning/success)
- [ ] Helper methods `GetSafetyRowClass()` and `GetSafetyStatus()` exist
- [ ] Design recommendation card with margin calculation
- [ ] Context-aware alerts (3 levels: danger/warning/success)
- [ ] PDF export button calls `generatePdf("results-content", filename)`
- [ ] Complete CSS styles copied from KeyConnection
- [ ] Engine follows 6-step calculation pattern
- [ ] All properties have units in comments
- [ ] Standard data (if applicable) with lookup function

**If unsure, open KeyConnection.razor and KeyConnectionEngine.cs and copy directly!**
