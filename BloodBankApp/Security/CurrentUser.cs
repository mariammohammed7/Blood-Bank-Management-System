using System.Security.Claims;
using BloodBankApp.Data;

namespace BloodBankApp.Security;

public record CurrentUser(int AccountId, string Username, string Role, int LinkedId, int? BankId)
{
    public static CurrentUser From(ClaimsPrincipal p)
    {
        int Num(string type) => int.TryParse(p.FindFirstValue(type), out var n) ? n : 0;
        int? bank = int.TryParse(p.FindFirstValue("bank"), out var b) ? b : null;
        return new CurrentUser(Num(ClaimTypes.NameIdentifier), p.Identity?.Name ?? "", p.FindFirstValue(ClaimTypes.Role) ?? "", Num("linked"), bank);
    }

    public bool IsBankScoped => Role is "Employee" or "Doctor";

    public int? Scope(int? requestedBank) => IsBankScoped ? BankId : requestedBank;

    public void RequireBank(int bank)
    {
        if (IsBankScoped && bank != BankId)
            throw new ApiException(403, "You can only work with records of your own blood bank.");
    }
}
