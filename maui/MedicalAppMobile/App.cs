using MedicalAppMobile.Pages;
using MedicalAppMobile.Services;

namespace MedicalAppMobile;

public class App : Application
{
    public App()
    {
        UserAppTheme = AppTheme.Dark;
        Resources = Theme.Build();
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var tabs = new TabbedPage
        {
            BarBackgroundColor = Theme.Surface,
            SelectedTabColor = Theme.Accent,
            UnselectedTabColor = Theme.Muted,
            Children =
            {
                Theme.Nav(new PatientsPage(), "Patients", "tab_patients.png"),
                Theme.Nav(new VisitesPage(), "Visites", "tab_visites.png"),
                Theme.Nav(new HonorairesPage(), "Honoraires", "tab_honoraires.png"),
                Theme.Nav(new DocumentsPage(), "Documents", "tab_documents.png"),
                Theme.Nav(new SettingsPage(), "Réglages", "tab_reglages.png")
            }
        };
        Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.TabbedPage.SetToolbarPlacement(tabs,
            Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.ToolbarPlacement.Bottom);
        return new Window(tabs);
    }

    protected override void OnResume()
    {
        base.OnResume();
        if (Preferences.Get("connected", false)) SyncRunner.Soon();
    }
}
