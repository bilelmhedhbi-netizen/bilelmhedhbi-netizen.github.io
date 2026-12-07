using Android.App;
using Android.Content;
using Android.Gms.Auth.Api.Identity;
using Android.Gms.Common.Apis;
using Android.Gms.Extensions;

namespace MedicalAppMobile.Services;

// Autorisation Google Drive avec les services Google Play (client OAuth "Android" : nom du paquet + empreinte SHA-1)
public static class GoogleAuth
{
    public const int RequestCode = 4242;
    private const string DriveScope = "https://www.googleapis.com/auth/drive.file";
    private static TaskCompletionSource<string?>? _pending;
    private static string? _token;
    private static DateTime _tokenAt;

    public static void Forget() { _token = null; }

    public static async Task<string?> GetTokenAsync(bool interactive)
    {
        if (_token != null && DateTime.UtcNow - _tokenAt < TimeSpan.FromMinutes(45)) return _token;
        var activity = Platform.CurrentActivity ?? throw new Exception("Application non prête.");
        var request = AuthorizationRequest.InvokeBuilder()
            .SetRequestedScopes(new List<Scope> { new Scope(DriveScope) })
            .Build();
        var result = await Identity.GetAuthorizationClient(activity).Authorize(request).AsAsync<AuthorizationResult>();
        if (result.HasResolution)
        {
            if (!interactive) return null;
            _pending = new TaskCompletionSource<string?>();
            activity.StartIntentSenderForResult(result.PendingIntent!.IntentSender, RequestCode, null, 0, 0, 0, null);
            var t = await _pending.Task;
            return Keep(t);
        }
        return Keep(result.AccessToken);
    }

    private static string? Keep(string? token)
    {
        _token = token;
        _tokenAt = DateTime.UtcNow;
        return token;
    }

    // Appele par MainActivity.OnActivityResult
    public static void OnResult(Activity activity, Result resultCode, Intent? data)
    {
        if (_pending == null) return;
        var pending = _pending;
        _pending = null;
        try
        {
            if (resultCode != Result.Ok || data == null) { pending.TrySetResult(null); return; }
            var r = Identity.GetAuthorizationClient(activity).GetAuthorizationResultFromIntent(data);
            pending.TrySetResult(r.AccessToken);
        }
        catch (Exception ex) { pending.TrySetException(ex); }
    }
}
