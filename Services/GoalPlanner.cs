using GastoGuru.Models;

namespace GastoGuru.Services;

public class GoalProjection
{
    public decimal Remaining { get; set; }
    public int? CashMonths { get; set; }
    public DateTime? CashDate { get; set; }

    public decimal MonthlyPayment { get; set; }
    public decimal TotalCost { get; set; }
    public decimal ExtraCost { get; set; }
    public int? MonthsToDownPayment { get; set; }
    public DateTime? PaidOffDate { get; set; }
    public bool CanAffordMonthly { get; set; }
}

// Plain math: how long until the user can buy the goal, in cash or by installment.
public static class GoalPlanner
{
    public static GoalProjection Project(Goal goal, decimal monthly, DateTime today)
    {
        GoalProjection p = new GoalProjection();

        // Straight cash: save the full price
        p.Remaining = Math.Max(0, goal.Price - goal.SavedSoFar);
        if (p.Remaining == 0)
        {
            p.CashMonths = 0;
            p.CashDate = today;
        }
        else if (monthly > 0)
        {
            p.CashMonths = (int)Math.Ceiling(p.Remaining / monthly);
            p.CashDate = today.AddMonths(p.CashMonths.Value);
        }

        // Installment: save the down payment, then pay every month (add-on interest)
        int months = goal.InstallmentMonths > 0 ? goal.InstallmentMonths : 12;
        decimal financed = Math.Max(0, goal.Price - goal.DownPayment);
        decimal interest = financed * goal.InterestRatePerYear / 100m * months / 12m;
        p.ExtraCost = Math.Round(interest, 2);
        p.TotalCost = Math.Round(goal.DownPayment + financed + interest, 2);
        p.MonthlyPayment = Math.Round((financed + interest) / months, 2);

        decimal downLeft = Math.Max(0, goal.DownPayment - goal.SavedSoFar);
        if (downLeft == 0)
        {
            p.MonthsToDownPayment = 0;
        }
        else if (monthly > 0)
        {
            p.MonthsToDownPayment = (int)Math.Ceiling(downLeft / monthly);
        }

        if (p.MonthsToDownPayment.HasValue)
        {
            p.PaidOffDate = today.AddMonths(p.MonthsToDownPayment.Value + months);
        }

        p.CanAffordMonthly = monthly > 0 && monthly >= p.MonthlyPayment;
        return p;
    }

    // How much this goal still needs this month (used to cap what the planner gives it)
    public static decimal StillNeeded(Goal goal)
    {
        if (goal.PaymentType == "Installment")
        {
            decimal downLeft = Math.Max(0, goal.DownPayment - goal.SavedSoFar);
            if (downLeft > 0) return downLeft;
            return Project(goal, 0, DateTime.Today).MonthlyPayment;
        }
        return Math.Max(0, goal.Price - goal.SavedSoFar);
    }
}
