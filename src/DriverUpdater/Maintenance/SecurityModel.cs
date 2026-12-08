namespace DriverUpdater.Maintenance;

public sealed record Antivirus(string Name, bool Enabled, bool UpToDate);

/// <summary>
/// The 2023 Secure Boot certificates that replace Microsoft's 2011 ones (KEK CA 2011 expired
/// 24 June 2026, Windows Production PCA 2011 on 19 October 2026). Without them the PC starts as
/// before but no longer receives security fixes for the early boot process.
/// </summary>
public enum SecureBootCertificates { Updated, Error, NotUpdated, InProgress, Unknown }

public static class SecureBootRules
{
    /// <summary>
    /// From Microsoft's own check: <c>UEFICA2023Status</c> under HKLM\SYSTEM\CurrentControlSet\Control\SecureBoot
    /// reads "Updated" on success, and a <c>UEFICA2023Error</c> value (under …\SecureBoot\Servicing)
    /// means an error occurred. Null when Secure Boot is off: the certificates are not in play.
    /// An absent status says nothing: Windows may not have started the update, or may be too old for it.
    /// </summary>
    public static SecureBootCertificates? Certificates(bool secureBootOn, object? status, bool errorPresent) =>
        !secureBootOn ? null
        : errorPresent ? SecureBootCertificates.Error
        : status is string text ? (text.Equals("Updated", StringComparison.OrdinalIgnoreCase) ? SecureBootCertificates.Updated
            // Windows is doing the work: not a problem to report (it would only worry a PC that is mid-way).
            : text.Equals("InProgress", StringComparison.OrdinalIgnoreCase) ? SecureBootCertificates.InProgress
            : SecureBootCertificates.NotUpdated)
        : SecureBootCertificates.Unknown;
}

/// <param name="PendingUpdates">Windows updates (not drivers) waiting, or null if Windows Update could not be asked.</param>
/// <param name="OtherFirewalls">
/// Firewalls of security suites (Norton, ESET…) that are on: Windows' own steps aside for them.
/// </param>
/// <param name="RestartPending">Windows waits for a restart to finish installing updates.</param>
public sealed record SecurityState(IReadOnlyList<Antivirus> Antiviruses, bool? FirewallOn, int? PendingUpdates,
    IReadOnlyList<string>? OtherFirewalls = null, bool RestartPending = false, SecureBootCertificates? SecureBoot = null)
{
    /// <summary>Some firewall guards the PC: Windows' own, or a suite's in its place.</summary>
    public bool? Firewalled => OtherFirewalls is { Count: > 0 } ? true : FirewallOn;

    /// <summary>What needs doing, in plain words; empty when all is well.</summary>
    public IReadOnlyList<string> Problems
    {
        get
        {
            var problems = new List<string>();
            if (Antiviruses.Count > 0 && !Antiviruses.Any(a => a.Enabled)) problems.Add(L.T("Aucun antivirus actif"));
            problems.AddRange(Antiviruses.Where(a => a.Enabled && !a.UpToDate).Select(a => L.F("{0} n'est pas à jour", a.Name)));
            if (Firewalled == false) problems.Add(L.T("Pare-feu Windows désactivé"));
            if (PendingUpdates > 0) problems.Add(L.F("{0} mise(s) à jour de Windows en attente", PendingUpdates));
            if (RestartPending) problems.Add(L.T("Redémarrage en attente pour finir des mises à jour"));
            if (SecureBoot is SecureBootCertificates.Error or SecureBootCertificates.NotUpdated) problems.Add(L.T("Certificats Secure Boot de 2023 pas en place"));
            return problems;
        }
    }
}

/// <summary>
/// Reads the "productState" Windows Security Center keeps for each antivirus: a packed number
/// whose middle nibble says on/off and low byte says whether its definitions are current.
/// For Microsoft Defender running and up to date, it is 0x061100 (397568).
/// </summary>
public static class SecurityCenter
{
    public static bool IsEnabled(uint productState) => ((productState >> 12) & 0xF) == 1;
    public static bool IsUpToDate(uint productState) => ((productState >> 4) & 0xF) == 0;

    /// <summary>
    /// An antivirus other than Microsoft Defender, and on. A disabled or expired one (the trial
    /// that came with the PC) protects nothing: it is no reason to leave Defender off.
    /// </summary>
    public static bool OtherActiveAntivirus(IEnumerable<Antivirus> antiviruses) =>
        antiviruses.Any(a => a.Enabled
                             && !a.Name.Contains("Defender", StringComparison.OrdinalIgnoreCase)
                             && !a.Name.Contains("Microsoft", StringComparison.OrdinalIgnoreCase));
}
