using Microsoft.JSInterop;

namespace MechanicalCalculatorWeb.Services;

/// <summary>
/// The visitor's answer to "may we use Google Analytics?". The answer itself lives in
/// js/consent.js, which is also what loads or removes Google Analytics; this only lets the
/// banner and the privacy page share it.
/// </summary>
public class ConsentService
{
    private readonly IJSRuntime _js;

    public ConsentService(IJSRuntime js) => _js = js;

    /// <summary>True accepted, false declined, null not answered yet.</summary>
    public bool? Granted { get; private set; }

    /// <summary>
    /// False until the browser has been asked, and stays false if js/consent.js is missing.
    /// Without that script nothing is collected, so there is nothing to ask about.
    /// </summary>
    public bool IsReady { get; private set; }

    public event Action? Changed;

    public async Task LoadAsync()
    {
        if (IsReady) return;

        try
        {
            Granted = Parse(await _js.InvokeAsync<string?>("mekanikaConsent.get"));
            IsReady = true;
            Changed?.Invoke();
        }
        catch (JSException)
        {
        }
    }

    public async Task SetAsync(bool granted)
    {
        await _js.InvokeVoidAsync("mekanikaConsent.set", granted);
        Granted = granted;
        Changed?.Invoke();
    }

    private static bool? Parse(string? value) => value switch
    {
        "granted" => true,
        "denied" => false,
        _ => null
    };
}
