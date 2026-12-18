using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Windows.Foundation;
using Windows.Security.Credentials.UI;
using Microsoft.Win32;

// Windows App SDK is not required. Use the desktop HWND-based WinRT interface.
[ComImport, Guid("39E050C3-4E74-441A-8DC0-B81104DF949C"), InterfaceType(ComInterfaceType.InterfaceIsIInspectable)]
interface IUserConsentVerifierInterop {
    [return: MarshalAs(UnmanagedType.IInspectable)]
    object RequestVerificationForWindowAsync(IntPtr hwnd, [MarshalAs(UnmanagedType.HString)] string message, ref Guid iid);
}

public partial class Studio {
    bool locked, verifying;
    int lockGeneration;
    string helloStatus;
    static IUserConsentVerifierInterop HelloFactory() {
        return (IUserConsentVerifierInterop)WindowsRuntimeMarshal.GetActivationFactory(typeof(UserConsentVerifier));
    }
    static Task<T> Complete<T>(IAsyncOperation<T> operation) {
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        operation.Completed = (op, state) => {
            try { result.TrySetResult(op.GetResults()); }
            catch (Exception ex) { result.TrySetException(ex); }
        };
        return result.Task;
    }
    static async Task<string> HelloAvailability() {
        try {
            if (HelloFactory() == null) return "Desktop verification is unavailable.";
            var available = await Complete(UserConsentVerifier.CheckAvailabilityAsync());
            if (available == UserConsentVerifierAvailability.Available) return null;
            if (available == UserConsentVerifierAvailability.NotConfiguredForUser) return "Set up Windows Hello in Windows sign-in options first.";
            if (available == UserConsentVerifierAvailability.DeviceBusy) return "Windows Hello is busy. Try again.";
            return "Windows Hello is unavailable on this device or disabled by policy.";
        } catch { return "Desktop Windows Hello is unavailable. Use a supported Windows 11 device."; }
    }
    async Task<bool> VerifyOwner(string message) {
        if (verifying) return false;
        int generation = lockGeneration;
        verifying = true;
        try {
            helloStatus = await HelloAvailability();
            if (helloStatus != null || generation != lockGeneration || !IsVisible || WindowState == WindowState.Minimized) return false;
            // Windows.Foundation.IAsyncOperation<UserConsentVerificationResult>
            var iid = new Guid("fd596ffd-2318-558f-9dbe-d21df43764a5");
            var request = (IAsyncOperation<UserConsentVerificationResult>)HelloFactory()
                .RequestVerificationForWindowAsync(new WindowInteropHelper(this).Handle, message, ref iid);
            var result = await Complete(request);
            if (result == UserConsentVerificationResult.Verified && generation == lockGeneration && IsVisible && WindowState != WindowState.Minimized) {
                helloStatus = null; return true;
            }
            helloStatus = "Verification was canceled or did not complete. Try again.";
        } catch { helloStatus = "Windows could not verify you. Check Windows sign-in options and try again."; }
        finally { verifying = false; }
        return false;
    }
    void BindLock() {
        SessionSwitchEventHandler handler = (s, e) => {
            if (e.Reason == SessionSwitchReason.SessionLock || e.Reason == SessionSwitchReason.ConsoleDisconnect || e.Reason == SessionSwitchReason.RemoteDisconnect)
                Dispatcher.BeginInvoke(new Action(LockScreen));
        };
        SystemEvents.SessionSwitch += handler;
        Closed += delegate { SystemEvents.SessionSwitch -= handler; };
        IsVisibleChanged += delegate { if (!IsVisible && !quitting) LockScreen(); };
    }
    void LockScreen() {
        lockGeneration++;
        if (!d.HelloLock || quitting) return;
        locked = true; helloStatus = null;
        if (toast != null) toast.Close();
        foreach (var dialog in OwnedWindows.Cast<Window>().ToArray()) dialog.Close();
        Go("Overview");
    }
    void LockedView() {
        var p = new StackPanel();
        p.Children.Add(T("IntelCheck is locked", 25, White, true));
        p.Children.Add(T("Verify with Windows Hello to see your watchlist and reports.", 15, Grey));
        if (helloStatus != null) p.Children.Add(T(helloStatus, 14, Amber));
        var unlock = Btn("Unlock with Windows Hello", async delegate {
            if (verifying) return;
            if (await VerifyOwner("Unlock IntelCheck")) locked = false;
            Go("Overview");
        }, true);
        unlock.HorizontalAlignment = HorizontalAlignment.Left;
        p.Children.Add(unlock);
        page.Children.Add(Box(p, 26));
    }
    void HelloCard() {
        var p = new StackPanel();
        p.Children.Add(T("Windows Hello app lock", 18, White, true));
        p.Children.Add(T("Lock on open, minimize or Windows session lock. Background checks still run. Desktop alerts hide result details while this setting is on. This protects the app window only.", 14, Grey));
        p.Children.Add(T("Requires Windows Hello on a supported PC. If Hello becomes unavailable, restore it in Windows sign-in options to regain access.", 13, Grey));
        var row = new WrapPanel();
        if (d.HelloLock) AddBtn(row, "Lock now", LockScreen);
        var toggle = Btn(d.HelloLock ? "Disable app lock" : "Enable app lock", async delegate {
            if (verifying || locked) return;
            bool enable = !d.HelloLock;
            if (await VerifyOwner(enable ? "Enable IntelCheck app lock" : "Disable IntelCheck app lock")) {
                d.HelloLock = enable;
                if (toast != null) toast.Close();
                Save();
            }
            Draw(false);
        });
        row.Children.Add(toggle); p.Children.Add(row);
        if (helloStatus != null) p.Children.Add(T(helloStatus, 14, Amber));
        page.Children.Add(Box(p));
    }
}
