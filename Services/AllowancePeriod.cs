namespace GastoGuru.Services;

public static class AllowancePeriod
{
    public const string SemiMonth = "SemiMonth"; // twice a month: 1st and 16th (kinsenas)

    public static string Normalize(string? frequency)
    {
        if (frequency == "Daily" || frequency == "Weekly" || frequency == SemiMonth || frequency == "Monthly")
        {
            return frequency;
        }
        return "Monthly";
    }

    public static DateTime GetStart(string? frequency, int resetDay, DateTime today)
    {
        string f = Normalize(frequency);

        if (f == "Daily")
        {
            return today.Date;
        }

        if (f == "Weekly")
        {
            int weekDay = resetDay;
            if (weekDay < 0 || weekDay > 6)
            {
                weekDay = 1;
            }
            int diff = ((int)today.DayOfWeek - weekDay + 7) % 7;
            return today.Date.AddDays(-diff);
        }

        if (f == SemiMonth)
        {
            int day = today.Day >= 16 ? 16 : 1;
            return new DateTime(today.Year, today.Month, day);
        }

        int monthDay = resetDay;
        if (monthDay < 1 || monthDay > 28)
        {
            monthDay = 1;
        }
        DateTime start = new DateTime(today.Year, today.Month, monthDay);
        if (start > today.Date)
        {
            start = start.AddMonths(-1);
        }
        return start;
    }

    public static DateTime GetNextReset(string? frequency, int resetDay, DateTime today)
    {
        string f = Normalize(frequency);
        DateTime start = GetStart(f, resetDay, today);

        if (f == "Daily")
        {
            return start.AddDays(1);
        }
        if (f == "Weekly")
        {
            return start.AddDays(7);
        }
        if (f == SemiMonth)
        {
            return start.Day == 1 ? start.AddDays(15) : new DateTime(start.Year, start.Month, 1).AddMonths(1);
        }
        return start.AddMonths(1);
    }

    public static string SpentLabel(string? frequency)
    {
        string f = Normalize(frequency);
        if (f == "Daily") return "Spent today";
        if (f == "Weekly") return "Spent this week";
        if (f == SemiMonth) return "Spent this cutoff";
        return "Spent this month";
    }

    public static string PeriodWord(string? frequency)
    {
        string f = Normalize(frequency);
        if (f == "Daily") return "today";
        if (f == "Weekly") return "this week";
        if (f == SemiMonth) return "this cutoff";
        return "this month";
    }

    public static string Label(string? frequency)
    {
        string f = Normalize(frequency);
        if (f == SemiMonth) return "Twice a month";
        return f;
    }

    // Turns the amount per payout into an amount per month.
    public static decimal ToMonthly(decimal amount, string? frequency)
    {
        string f = Normalize(frequency);
        decimal result = amount;
        if (f == "Daily") result = amount * 30m;
        if (f == "Weekly") result = amount * 52m / 12m;
        if (f == SemiMonth) result = amount * 2m;
        return Math.Round(result, 2);
    }
}