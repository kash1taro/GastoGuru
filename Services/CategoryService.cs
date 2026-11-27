using GastoGuru.Data;
using GastoGuru.Models;
using Microsoft.EntityFrameworkCore;

namespace GastoGuru.Services;

public class CategoryService
{
    // 8 colors for categories, the last one (gray) is used for "Others"
    public static readonly string[] Palette = new string[]
    {
        "#f5a742", "#4f86e0", "#8a63d2", "#2bb3d4", "#e0568f", "#e3c13a", "#1f8a70", "#8cc63f", "#9aa8ae"
    };

    private readonly AppDbContext _db;

    public CategoryService(AppDbContext db)
    {
        _db = db;
    }

    public static bool IsOthers(string name)
    {
        return string.Equals(name, "Others", StringComparison.OrdinalIgnoreCase);
    }

    // The default categories come from the app's own list (ExpenseCategories),
    // so the keyword categorizer and the AI keep working. "Personal Needs" is added.
    public static List<string> GetDefaultNames()
    {
        List<string> names = new List<string>();

        foreach (string name in ExpenseCategories.All)
        {
            if (!IsOthers(name))
            {
                names.Add(name);
            }
        }

        bool hasPersonal = false;
        foreach (string name in names)
        {
            if (string.Equals(name, "Personal Needs", StringComparison.OrdinalIgnoreCase))
            {
                hasPersonal = true;
            }
        }
        if (!hasPersonal)
        {
            names.Add("Personal Needs");
        }

        names.Add("Others");
        return names;
    }

    private static string ColorFor(int index, string name)
    {
        if (IsOthers(name))
        {
            return "#9aa8ae";
        }
        return Palette[index % (Palette.Length - 1)];
    }

    // Creates the default categories the first time a user needs them.
    public void EnsureDefaults(string userId)
    {
        var anyQuery = from c in _db.Categories
                       where c.UserId == userId
                       select c.Id;
        if (anyQuery.Any())
        {
            return;
        }

        List<string> defaults = GetDefaultNames();

        for (int i = 0; i < defaults.Count; i++)
        {
            Category category = new Category();
            category.UserId = userId;
            category.Name = defaults[i];
            category.Color = ColorFor(i, defaults[i]);
            category.IsDefault = true;
            _db.Categories.Add(category);
        }

        // Keep any other category names that old expenses already use
        var usedQuery = (from e in _db.Expenses
                         where e.UserId == userId
                         select e.Category).Distinct();
        int colorIndex = defaults.Count;
        foreach (string usedName in usedQuery.ToList())
        {
            if (string.IsNullOrWhiteSpace(usedName))
            {
                continue;
            }

            bool known = false;
            foreach (string defaultName in defaults)
            {
                if (string.Equals(defaultName, usedName, StringComparison.OrdinalIgnoreCase))
                {
                    known = true;
                }
            }

            if (!known)
            {
                Category extra = new Category();
                extra.UserId = userId;
                extra.Name = usedName;
                extra.Color = ColorFor(colorIndex, usedName);
                extra.IsDefault = false;
                _db.Categories.Add(extra);
                colorIndex++;
            }
        }

        try
        {
            _db.SaveChanges();
        }
        catch (DbUpdateException)
        {
            // Another request created them at the same time. Nothing to do.
        }
    }

    public void EnsureOthers(string userId)
    {
        EnsureDefaults(userId);

        var query = from c in _db.Categories
                    where c.UserId == userId && c.Name == "Others"
                    select c;
        if (query.Any())
        {
            return;
        }

        Category others = new Category();
        others.UserId = userId;
        others.Name = "Others";
        others.Color = "#9aa8ae";
        others.IsDefault = true;
        _db.Categories.Add(others);
        _db.SaveChanges();
    }

    public List<Category> GetCategories(string userId)
    {
        EnsureDefaults(userId);

        var query = from c in _db.Categories
                    where c.UserId == userId
                    orderby c.IsDefault descending, c.Id
                    select c;
        return query.ToList();
    }

    public List<string> GetNames(string userId)
    {
        List<string> names = new List<string>();
        foreach (Category category in GetCategories(userId))
        {
            names.Add(category.Name);
        }
        return names;
    }

    public Dictionary<string, string> GetColorMap(string userId)
    {
        Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Category category in GetCategories(userId))
        {
            map[category.Name] = category.Color;
        }
        return map;
    }
}
