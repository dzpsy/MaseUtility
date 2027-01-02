using Win11GamingOptimizer.Models;

namespace Win11GamingOptimizer.Services;

public static class TweakApplyReasonService
{
    public static string FormatState(bool? state) => state switch
    {
        true => Localizer.T("EIN", "ON"),
        false => Localizer.T("AUS", "OFF"),
        null => Localizer.T("Unbekannt", "Unknown")
    };

    private static readonly string[] ErrorKeywords =
    [
        "fehler", "error", "warnung", "warning", "denied", "verweigert", "access is denied",
        "blockiert", "blocked", "nicht gefunden", "not found", "not supported", "nicht unterstützt",
        "failed", "fehlgeschlagen", "exit ", "ungültig", "invalid", "secure boot", "permission",
        "zugriff", "exception", "cannot", "konnte nicht", "could not", "nicht verfügbar", "unavailable"
    ];

    public static string DiagnoseNotAppliedReason(
        TweakItem tweak,
        bool desiredEnabled,
        bool applyReturnedTrue,
        IReadOnlyList<string>? capturedLogs,
        Exception? exception = null)
    {
        if (exception is UnauthorizedAccessException)
        {
            return Localizer.T(
                "Zugriff verweigert (Adminrechte, TrustedInstaller-Schutz oder Sicherheitsrichtlinie).",
                "Access denied (admin rights, TrustedInstaller protection, or security policy).");
        }

        if (exception != null)
        {
            return TrimSingleLine(exception.Message, 180);
        }

        if (capturedLogs != null && capturedLogs.Count > 0)
        {
            string? bestLine = null;
            for (int i = capturedLogs.Count - 1; i >= 0; i--)
            {
                var raw = capturedLogs[i]?.Trim();
                if (string.IsNullOrEmpty(raw)) continue;
                if (raw.StartsWith("[APPLY]", StringComparison.OrdinalIgnoreCase)
                    || raw.StartsWith("[REVERT]", StringComparison.OrdinalIgnoreCase)
                    || raw.StartsWith("[VERIFY-WARN]", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (ErrorKeywords.Any(k => raw.Contains(k, StringComparison.OrdinalIgnoreCase)))
                {
                    bestLine = raw;
                    break;
                }
            }

            if (!string.IsNullOrWhiteSpace(bestLine))
            {
                return TrimSingleLine(bestLine, 180);
            }
        }

        var target = (tweak.TechnicalSummary ?? string.Empty).ToLowerInvariant();
        var id = (tweak.Id ?? string.Empty).ToLowerInvariant();

        if (target.Contains("bcdedit") || id.Contains("bcd") || id.Contains("timer"))
        {
            return Localizer.T(
                "Boot-Einstellung ggf. durch Secure Boot, Virtualisierung oder ausstehenden Neustart geschützt.",
                "Boot setting may be blocked by Secure Boot, virtualization, or a pending reboot.");
        }

        if (target.Contains("netadapter") || target.Contains("netsh") || id.Contains("nic_"))
        {
            return Localizer.T(
                "Netzwerktreiber unterstützt diese Eigenschaft evtl. nicht oder hat den Wert nicht übernommen.",
                "Network adapter driver may not support this property or did not retain the value.");
        }

        if (id.Contains("usb") || id.Contains("msi"))
        {
            return Localizer.T(
                "Geräte-/PCIe-Treiber unterstützt das Flag evtl. nicht oder erfordert einen Neustart.",
                "Device or PCIe driver may not support this flag or requires a reboot.");
        }

        if (id.Contains("hvci") || id.Contains("vbs") || target.Contains("defender") || target.Contains("deviceguard"))
        {
            return Localizer.T(
                "Durch Windows-Sicherheit (Tamper Protection, VBS/Core Isolation) oder Richtlinie geschützt.",
                "Protected by Windows Security (Tamper Protection, VBS/Core Isolation) or system policy.");
        }

        if (target.Contains("powercfg") || id.Contains("power"))
        {
            return Localizer.T(
                "Energieplan-Wert ggf. durch Modern Standby, Laptop-BIOS oder OEM-Treiber gesperrt.",
                "Power setting may be locked by Modern Standby, laptop firmware, or an OEM driver.");
        }

        if (target.Contains("mmagent") || id.Contains("hiber") || id.Contains("ram_"))
        {
            return Localizer.T(
                "Windows-Speicherfunktion evtl. bereits im Zielzustand, gesperrt oder erst nach Neustart sichtbar.",
                "Windows memory feature may be locked, unsupported on this setup, or apply after reboot.");
        }

        if (target.Contains("sc stop") || target.Contains("sc config") || target.Contains("scheduledtask") || id.Contains("sysmain") || id.Contains("wsearch"))
        {
            return Localizer.T(
                "Dienst/Task fehlt auf diesem System oder wurde durch Windows sofort wieder geschützt.",
                "Service or task is missing on this system or protected by Windows.");
        }

        if (!applyReturnedTrue)
        {
            return Localizer.T(
                "Befehl oder Registry-Schreibvorgang wurde nicht erfolgreich abgeschlossen (Details im Live-Log).",
                "Command or registry write did not complete successfully (see live log for details).");
        }

        return desiredEnabled
            ? Localizer.T(
                "Wert wurde geschrieben, aber beim direkten Nachprüfen nicht als EIN bestätigt (evtl. Richtlinie/Treiber).",
                "Value was written, but immediate verification did not read it back as ON (possible policy/driver override).")
            : Localizer.T(
                "Wert wurde zurückgesetzt, aber beim direkten Nachprüfen nicht als AUS bestätigt (evtl. Richtlinie/Treiber).",
                "Value was reverted, but immediate verification did not read it back as OFF (possible policy/driver override).");
    }

    private static string TrimSingleLine(string text, int maxLen)
    {
        var single = string.Join(" ", text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            .Trim();
        if (single.Length <= maxLen) return single;
        return single[..(maxLen - 1)].TrimEnd() + "…";
    }
}

