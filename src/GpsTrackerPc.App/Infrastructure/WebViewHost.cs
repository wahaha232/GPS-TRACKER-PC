using System.Diagnostics;
using GpsTrackerPc.Core.Util;
using Microsoft.Web.WebView2.Core;

namespace GpsTrackerPc.App.Infrastructure;

/// <summary>三個內嵌網頁（紀錄、模擬、好友）共用的 WebView2 設定。</summary>
internal static class WebViewHost
{
    /// <summary>
    /// 共用設定，並只允許停留在自己的本機頁面：
    /// 其他網址（包含開新視窗）一律交給系統瀏覽器，不在 App 裡開。
    /// </summary>
    public static void Configure(CoreWebView2 core, params string[] allowedHosts)
    {
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreDefaultContextMenusEnabled = true;
#if DEBUG
        core.Settings.AreDevToolsEnabled = true;
#else
        core.Settings.AreDevToolsEnabled = false;
#endif

        core.NavigationStarting += (_, e) =>
        {
            if (e.Uri == "about:blank" || LocalSafety.IsLocalPage(e.Uri, allowedHosts))
            {
                return;
            }

            e.Cancel = true;
            OpenExternal(e.Uri);
        };
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            OpenExternal(e.Uri);
        };
    }

    public static void OpenExternal(string uri)
    {
        if (!LocalSafety.IsExternalWebLink(uri))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(new Uri(uri).AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // 沒有預設瀏覽器時忽略。
        }
    }
}
