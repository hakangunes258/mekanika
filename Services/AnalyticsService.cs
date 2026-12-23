using Microsoft.JSInterop;

namespace MechanicalCalculatorWeb.Services;

/// <summary>
/// Google Analytics 4 event tracking service for Mekanika
/// Provides typed methods for tracking user interactions across calculator modules
///
/// NOTHING A VISITOR TYPES, AND NO RESULT, MAY BE SENT FROM HERE. The privacy page says so.
/// Until Dec 2026 thirteen calculators passed diameters, loads and safety factors along with
/// "calculation_completed", and the validation messages (which quote the inputs) along with
/// "calculation_error". The methods therefore take a module name and a fixed event type and
/// nothing else - do not add a parameters dictionary or a message back.
///
/// Events leave the browser only after the visitor accepted analytics (js/consent.js).
/// </summary>
public class AnalyticsService
{
    private readonly IJSRuntime _jsRuntime;

    public AnalyticsService(IJSRuntime jsRuntime)
    {
        _jsRuntime = jsRuntime;
    }

    /// <summary>Track successful calculation completion. The module only, never its inputs.</summary>
    /// <param name="moduleName">Calculator module name (e.g., "key-connection")</param>
    public Task TrackCalculationCompleted(string moduleName)
        => TrackEvent("calculation_completed", new Dictionary<string, object>
        {
            { "module_name", moduleName }
        });

    /// <summary>Track PDF export/download</summary>
    /// <param name="moduleName">Calculator module name</param>
    public Task TrackPdfDownload(string moduleName)
        => TrackEvent("pdf_download", new Dictionary<string, object>
        {
            { "module_name", moduleName },
            { "file_type", "pdf" }
        });

    /// <summary>
    /// Track opening the 3D geometry viewer from a results page
    /// </summary>
    /// <param name="moduleName">Calculator module name</param>
    public async Task TrackGeometryView(string moduleName)
    {
        await TrackEvent("view_3d_geometry", new Dictionary<string, object>
        {
            { "module_name", moduleName }
        });
    }

    /// <summary>
    /// Track generating a shareable link for a calculation
    /// </summary>
    /// <param name="moduleName">Calculator module name</param>
    /// <param name="copiedToClipboard">False when the browser refused clipboard access</param>
    public async Task TrackCalculationShared(string moduleName, bool copiedToClipboard)
    {
        await TrackEvent("calculation_shared", new Dictionary<string, object>
        {
            { "module_name", moduleName },
            { "copied_to_clipboard", copiedToClipboard }
        });
    }

    /// <summary>
    /// Track opening a calculation from a shared link
    /// </summary>
    /// <param name="moduleName">Calculator module name</param>
    public async Task TrackSharedLinkOpened(string moduleName)
    {
        await TrackEvent("shared_link_opened", new Dictionary<string, object>
        {
            { "module_name", moduleName }
        });
    }

    /// <summary>
    /// Track calculation errors and validation failures. The message itself stays in the
    /// browser: validation messages quote the values that were entered.
    /// </summary>
    /// <param name="moduleName">Calculator module name</param>
    /// <param name="errorType">Fixed error type (e.g., "validation_failed", "calculation_failed")</param>
    public Task TrackCalculationError(string moduleName, string errorType)
        => TrackEvent("calculation_error", new Dictionary<string, object>
        {
            { "module_name", moduleName },
            { "error_type", errorType }
        });

    /// <summary>
    /// Track video tutorial clicks (for future YouTube integration)
    /// </summary>
    /// <param name="moduleName">Calculator module name</param>
    /// <param name="videoId">YouTube video ID</param>
    /// <param name="videoTitle">Video title</param>
    public async Task TrackVideoClick(string moduleName, string videoId, string videoTitle)
    {
        await TrackEvent("video_click", new Dictionary<string, object>
        {
            { "module_name", moduleName },
            { "video_id", videoId },
            { "video_title", videoTitle },
            { "source", "module_page" }
        });
    }

    /// <summary>
    /// Track page/module view
    /// </summary>
    /// <param name="pagePath">Page URL path (e.g., "/key-connection")</param>
    /// <param name="pageTitle">Page title</param>
    public async Task TrackPageView(string pagePath, string pageTitle)
    {
        await TrackEvent("page_view", new Dictionary<string, object>
        {
            { "page_path", pagePath },
            { "page_title", pageTitle }
        });
    }

    /// <summary>
    /// Track related calculator navigation
    /// </summary>
    /// <param name="fromModule">Source module</param>
    /// <param name="toModule">Destination module</param>
    public async Task TrackRelatedCalculatorClick(string fromModule, string toModule)
    {
        await TrackEvent("related_calculator_click", new Dictionary<string, object>
        {
            { "from_module", fromModule },
            { "to_module", toModule },
            { "engagement_type", "related_navigation" }
        });
    }

    /// <summary>
    /// Track user feedback submission
    /// </summary>
    /// <param name="moduleName">Calculator module name</param>
    /// <param name="rating">Star rating (1-5)</param>
    /// <param name="hasComment">Whether user provided a comment</param>
    public async Task TrackFeedbackSubmitted(string moduleName, int rating, bool hasComment)
    {
        await TrackEvent("feedback_submitted", new Dictionary<string, object>
        {
            { "module_name", moduleName },
            { "rating", rating },
            { "has_comment", hasComment },
            { "feedback_type", "star_rating" }
        });
    }

    /// <summary>
    /// Track when user skips feedback widget
    /// </summary>
    /// <param name="moduleName">Calculator module name</param>
    public async Task TrackFeedbackSkipped(string moduleName)
    {
        await TrackEvent("feedback_skipped", new Dictionary<string, object>
        {
            { "module_name", moduleName },
            { "action", "dismissed" }
        });
    }

    /// <summary>
    /// Get current session ID for tracking
    /// </summary>
    /// <returns>Session ID string or empty if not available</returns>
    public async Task<string> GetSessionId()
    {
        try
        {
            return await _jsRuntime.InvokeAsync<string>("getSessionId");
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// Hands one event to js/analytics.js, which drops it unless the visitor accepted
    /// analytics. Fails silently: analytics must never disturb a calculation.
    /// </summary>
    private async Task TrackEvent(string eventName, Dictionary<string, object> parameters)
    {
        try
        {
            await _jsRuntime.InvokeAsync<bool>("sendGAEvent", eventName, parameters);
        }
        catch
        {
            // storage blocked, script missing or offline: no event, no consequence
        }
    }
}
