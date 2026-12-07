using System;

namespace _1RM.Service;

// Retain the existing command model and theme callback; WPF owns popup geometry.
internal sealed class TrayMenu : RoundedTrayMenu
{
    public TrayMenu(Func<bool> isDark) : base(isDark) { }
}
