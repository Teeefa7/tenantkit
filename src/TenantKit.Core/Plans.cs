namespace TenantKit.Core;

public record Plan(PlanCode Code, string Name, decimal MonthlyPrice, int? MaxProjects, int? MaxMembers, bool ApiAccess, string[] Features);

public static class Plans
{
    public static readonly Plan Free = new(PlanCode.Free, "Free", 0m, 3, 2, false,
        ["3 projects", "2 team members", "Community support"]);

    public static readonly Plan Pro = new(PlanCode.Pro, "Pro", 29m, 25, 10, true,
        ["25 projects", "10 team members", "REST API access", "Email support"]);

    public static readonly Plan Business = new(PlanCode.Business, "Business", 99m, null, null, true,
        ["Unlimited projects", "Unlimited team members", "REST API access", "Priority support"]);

    public static readonly IReadOnlyList<Plan> All = [Free, Pro, Business];

    public static Plan Get(PlanCode code) => All.First(p => p.Code == code);

    public static bool TryParse(string? value, out PlanCode code) =>
        Enum.TryParse(value, ignoreCase: true, out code) && Enum.IsDefined(code);
}

/// <summary>Thrown when an action would go over the tenant's plan limit.</summary>
public class PlanLimitException(string message) : Exception(message);
