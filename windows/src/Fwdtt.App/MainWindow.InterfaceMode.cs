using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Fwdtt.Core;

namespace Fwdtt.App;

internal sealed partial class MainWindow
{
    // Owner tools are available on every local (non-managed) profile. Managed
    // profiles keep the compact user navigation and never expose server tools.
    private bool OwnerInterface => !profiles.Profiles[profiles.SelectedSlot].Managed;
}
