using Android.Content;
using Android.Print;
using Android.Webkit;

namespace MedicalAppMobile.Services;

// Fonctions propres a Android : message bref (toast) et impression / PDF d'une page HTML
public static class Native
{
    public static void Toast(string message) => MainThread.BeginInvokeOnMainThread(() =>
    {
        try { Android.Widget.Toast.MakeText(Android.App.Application.Context, message, Android.Widget.ToastLength.Short)?.Show(); } catch { }
    });

    private static Android.Webkit.WebView? _keep;   // garde la vue en memoire pendant l'impression

    public static void Print(string html, string jobName)
    {
        var activity = Platform.CurrentActivity ?? throw new Exception("Application non prête.");
        var wv = new Android.Webkit.WebView(activity);
        wv.Settings.JavaScriptEnabled = true;
        wv.SetWebViewClient(new PrintClient(activity, jobName));
        wv.LoadDataWithBaseURL(null, html, "text/html", "utf-8", null);
        _keep = wv;
    }

    private sealed class PrintClient : WebViewClient
    {
        private readonly Android.App.Activity _act;
        private readonly string _job;
        private bool _done;
        public PrintClient(Android.App.Activity act, string job) { _act = act; _job = job; }

        public override void OnPageFinished(Android.Webkit.WebView? view, string? url)
        {
            base.OnPageFinished(view, url);
            if (_done || view == null) return;
            _done = true;
            _ = Task.Delay(500).ContinueWith(_ => MainThread.BeginInvokeOnMainThread(() =>
            {
                try
                {
                    var pm = (PrintManager?)_act.GetSystemService(Context.PrintService);
                    if (pm == null) { Toast("Impression indisponible sur ce téléphone."); return; }
                    var attrs = new PrintAttributes.Builder()
                        .SetMediaSize(Prefs.A5 ? PrintAttributes.MediaSize.IsoA5! : PrintAttributes.MediaSize.IsoA4!)!
                        .Build();
                    pm.Print(_job, view.CreatePrintDocumentAdapter(_job), attrs);
                }
                catch (Exception ex) { Toast("Impression impossible : " + ex.Message); }
            }));
        }
    }
}
