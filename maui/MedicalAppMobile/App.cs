using MedicalAppMobile.Pages;

namespace MedicalAppMobile;

public class App : Application
{
    public App()
    {
        UserAppTheme = AppTheme.Dark;
        Resources = Theme.Build();
    }

    protected override Window CreateWindow(IActivationState? activationState) =>
        new Window(new NavigationPage(new PatientsPage())
        {
            BarBackgroundColor = Theme.Surface,
            BarTextColor = Theme.Text
        });
}
