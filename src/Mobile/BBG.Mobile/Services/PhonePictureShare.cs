using BBG.Web.UI.Riding;

namespace BBG.Mobile.Services;

/// <summary>Hands a ride's picture to the phone's own share sheet (WhatsApp, Instagram, the gallery…): the web view inside the app has none.</summary>
internal sealed class PhonePictureShare : IPictureShare
{
    public async Task<bool> ShareAsync(byte[] picture, string fileName, string title)
    {
        var file = Path.Combine(FileSystem.CacheDirectory, fileName);
        await File.WriteAllBytesAsync(file, picture);
        await MainThread.InvokeOnMainThreadAsync(() => Share.Default.RequestAsync(new ShareFileRequest(title, new ShareFile(file, "image/jpeg"))));
        return true;
    }
}
