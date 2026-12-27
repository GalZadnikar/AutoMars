using System.Collections.Generic;
using System.Text;

/// Helpers for a price made of several materials (a list of MaterialCost: "120 SAND + 6 METAL").
/// Tools, weapons and repairs hand out their price as such a list, so the popups don't care which materials are in it.
public static class Bill
{
    public static void Add(List<MaterialCost> bill, ResourceKind kind, int amount)
    {
        if (amount > 0) bill.Add(new MaterialCost(kind, amount));
    }

    static int Have(ResourceKind kind) => Economy.Instance != null ? Economy.Instance.Get(kind) : 0;

    /// The player owns everything on the bill (always true with FREE BUILD on).
    public static bool CanPay(List<MaterialCost> bill)
    {
        if (BuildMode.FreeBuild) return true;
        if (Economy.Instance == null) return false;
        for (int i = 0; i < bill.Count; i++)
            if (Have(bill[i].kind) < bill[i].amount) return false;
        return true;
    }

    /// Takes everything on the bill, or nothing (false) when something is missing.
    public static bool Pay(List<MaterialCost> bill)
    {
        if (!CanPay(bill)) return false;
        if (BuildMode.FreeBuild) return true;
        for (int i = 0; i < bill.Count; i++) Economy.Instance.TrySpend(bill[i].kind, bill[i].amount);
        return true;
    }

    /// How much of the bill the player owns, 0..1 (every unit counts the same).
    public static float Progress(List<MaterialCost> bill)
    {
        int need = 0, have = 0;
        for (int i = 0; i < bill.Count; i++)
        {
            need += bill[i].amount;
            have += System.Math.Min(Have(bill[i].kind), bill[i].amount);
        }
        return need > 0 ? have / (float)need : 1f;
    }

    /// The material that is missing the most (null = nothing missing).
    public static MaterialCost FirstMissing(List<MaterialCost> bill)
    {
        for (int i = 0; i < bill.Count; i++)
            if (Have(bill[i].kind) < bill[i].amount) return bill[i];
        return null;
    }

    /// "NEED 12 SAND + 4 METAL MORE" (for a toast).
    public static string MissingText(List<MaterialCost> bill)
    {
        var sb = new StringBuilder();
        int kinds = 0;
        for (int i = 0; i < bill.Count; i++)
        {
            int miss = bill[i].amount - Have(bill[i].kind);
            if (miss <= 0) continue;
            sb.Append(kinds++ == 0 ? "NEED " : " + ").Append(miss).Append(' ').Append(Economy.Name(bill[i].kind));
        }
        return kinds == 0 ? "NOT ENOUGH MATERIALS" : sb.Append(" MORE").ToString();
    }

    /// Short button text: "NEED SAND", or "NEED MORE" when several things are missing.
    public static string NeedLabel(List<MaterialCost> bill)
    {
        MaterialCost miss = null;
        int kinds = 0;
        for (int i = 0; i < bill.Count; i++)
            if (Have(bill[i].kind) < bill[i].amount) { kinds++; if (miss == null) miss = bill[i]; }
        return kinds == 0 ? "NOT ENOUGH" : kinds > 1 ? "NEED MORE" : "NEED " + Economy.Name(miss.kind);
    }

    /// A number that changes whenever something the bill shows changes (what is needed and what the player has).
    public static int Signature(List<MaterialCost> bill)
    {
        int s = 17;
        for (int i = 0; i < bill.Count; i++) s = ((s * 31 + (int)bill[i].kind) * 31 + bill[i].amount) * 31 + Have(bill[i].kind);
        return s * 2 + (BuildMode.FreeBuild ? 1 : 0);
    }
}
