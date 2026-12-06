using Android.App;
using Android.Runtime;
using BBG.Mobile.Platforms.Android.Push;

namespace BBG.Mobile;

[Application]
public class MainApplication(IntPtr handle, JniHandleOwnership ownership) : MauiApplication(handle, ownership)
{
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

    public override void OnCreate()
    {
        base.OnCreate();
        FirebaseSetup.Initialize(this);
    }
}
