namespace GastoGuru.Services;

public static class AllowancePeriod
{
    public static string Normalize(string? frequency)
    {
        if (frequency == "Daily" || frequency == "Weekly" || frequency == "Monthly")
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
        return start.AddMonths(1);
    }

    public static string SpentLabel(string? frequency)
    {
        string f = Normalize(frequency);
        if (f == "Daily")
        {
            return "Spent today";
        }
        if (f == "Weekly")
        {
            return "Spent this week";
        }
        return "Spent this month";
    }
}
