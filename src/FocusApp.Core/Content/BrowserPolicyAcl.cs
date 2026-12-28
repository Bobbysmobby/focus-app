namespace FocusApp.Core.Content;

/// <summary>
/// One access-control entry on a browser policy registry key.
/// Rights use the same values as Windows RegistryRights.
/// </summary>
public readonly record struct BrowserPolicyAce(string Sid, int Rights, bool Allow, bool Inherited = false);

/// <summary>
/// Chrome, Edge, and Firefox read HKLM policy keys as the signed-in user.
/// Those keys must stay readable. Users still must not be able to write them.
/// </summary>
public static class BrowserPolicyAcl
{
    public const int QueryValues = 0x0001;
    public const int SetValue = 0x0002;
    public const int CreateSubKey = 0x0004;
    public const int EnumerateSubKeys = 0x0008;
    public const int Notify = 0x0010;
    public const int CreateLink = 0x0020;
    public const int Delete = 0x00010000;
    public const int ReadPermissions = 0x00020000;
    public const int ChangePermissions = 0x00040000;
    public const int TakeOwnership = 0x00080000;

    /// <summary>Same bits as RegistryRights.ReadKey.</summary>
    public const int ReadKey = QueryValues | EnumerateSubKeys | Notify | ReadPermissions;

    /// <summary>Same bits as RegistryRights.FullControl / KEY_ALL_ACCESS.</summary>
    public const int FullControl = 0x000F003F;

    /// <summary>Rights that let a principal change a policy key or its ACL.</summary>
    public const int WriteMask =
        SetValue | CreateSubKey | CreateLink | Delete | ChangePermissions | TakeOwnership;

    public const string LocalSystemSid = "S-1-5-18";
    public const string BuiltinAdministratorsSid = "S-1-5-32-544";
    public const string AuthenticatedUserSid = "S-1-5-11";
    public const string BuiltinUsersSid = "S-1-5-32-545";

    public static readonly string[] PolicyKeys =
    [
        ChromiumPolicy.ChromeKey,
        ChromiumPolicy.ChromeUrlBlocklistKey,
        ChromiumPolicy.EdgeKey,
        ChromiumPolicy.EdgeUrlBlocklistKey,
        ChromiumPolicy.FirefoxKey,
    ];

    public static IReadOnlyList<BrowserPolicyAce> RequiredAllowRules { get; } =
    [
        new(LocalSystemSid, FullControl, Allow: true),
        new(BuiltinAdministratorsSid, FullControl, Allow: true),
        new(AuthenticatedUserSid, ReadKey, Allow: true),
        new(BuiltinUsersSid, ReadKey, Allow: true),
    ];

    public static bool IsAdministratorSid(string sid) =>
        sid.Equals(LocalSystemSid, StringComparison.OrdinalIgnoreCase)
        || sid.Equals(BuiltinAdministratorsSid, StringComparison.OrdinalIgnoreCase);

    public static bool GrantsWrite(int rights) => (rights & WriteMask) != 0;

    public static bool GrantsRead(int rights) => (rights & ReadKey) == ReadKey || (rights & FullControl) == FullControl;

    /// <summary>
    /// Builds the explicit Allow rules that belong on a repaired policy key.
    /// Deny rules are dropped. Inherited rules are dropped so the key can inherit again.
    /// Non-admin write rights are removed. Required read and admin rules are added.
    /// </summary>
    public static IReadOnlyList<BrowserPolicyAce> Normalize(IEnumerable<BrowserPolicyAce> existing)
    {
        var kept = new List<BrowserPolicyAce>();
        foreach (var rule in existing)
        {
            if (!rule.Allow || rule.Inherited)
            {
                continue;
            }

            if (!IsAdministratorSid(rule.Sid) && GrantsWrite(rule.Rights))
            {
                var readOnly = rule.Rights & ~WriteMask;
                if (readOnly == 0)
                {
                    continue;
                }

                kept.Add(rule with { Rights = readOnly });
                continue;
            }

            kept.Add(rule);
        }

        foreach (var required in RequiredAllowRules)
        {
            kept.RemoveAll(rule =>
                rule.Allow
                && rule.Sid.Equals(required.Sid, StringComparison.OrdinalIgnoreCase));
            kept.Add(required);
        }

        return kept;
    }

    public static bool InheritanceShouldBeEnabled => true;

    public static bool AllowsUserRead(IEnumerable<BrowserPolicyAce> rules, bool inheritanceEnabled)
    {
        if (HasDenyForUsers(rules))
        {
            return false;
        }

        if (inheritanceEnabled)
        {
            return true;
        }

        return HasAllowRead(rules, AuthenticatedUserSid) || HasAllowRead(rules, BuiltinUsersSid);
    }

    public static bool NonAdminHasWrite(IEnumerable<BrowserPolicyAce> rules) =>
        rules.Any(rule => rule.Allow && !IsAdministratorSid(rule.Sid) && GrantsWrite(rule.Rights));

    public static bool HasDenyRules(IEnumerable<BrowserPolicyAce> rules) =>
        rules.Any(rule => !rule.Allow);

    public static bool HasRequiredAllows(IEnumerable<BrowserPolicyAce> rules)
    {
        var list = rules as IReadOnlyList<BrowserPolicyAce> ?? rules.ToList();
        return RequiredAllowRules.All(required =>
            list.Any(rule =>
                rule.Allow
                && !rule.Inherited
                && rule.Sid.Equals(required.Sid, StringComparison.OrdinalIgnoreCase)
                && (rule.Rights & required.Rights) == required.Rights));
    }

    public static bool IsNormalized(IEnumerable<BrowserPolicyAce> rules, bool inheritanceEnabled)
    {
        var explicitRules = rules.Where(rule => !rule.Inherited).ToList();
        return inheritanceEnabled
            && InheritanceShouldBeEnabled
            && !HasDenyRules(explicitRules)
            && HasRequiredAllows(explicitRules)
            && !NonAdminHasWrite(explicitRules)
            && AllowsUserRead(explicitRules, inheritanceEnabled);
    }

    private static bool HasDenyForUsers(IEnumerable<BrowserPolicyAce> rules) =>
        rules.Any(rule =>
            !rule.Allow
            && (rule.Sid.Equals(AuthenticatedUserSid, StringComparison.OrdinalIgnoreCase)
                || rule.Sid.Equals(BuiltinUsersSid, StringComparison.OrdinalIgnoreCase)
                || rule.Sid.Equals("S-1-1-0", StringComparison.OrdinalIgnoreCase)));

    private static bool HasAllowRead(IEnumerable<BrowserPolicyAce> rules, string sid) =>
        rules.Any(rule =>
            rule.Allow
            && rule.Sid.Equals(sid, StringComparison.OrdinalIgnoreCase)
            && GrantsRead(rule.Rights));
}
