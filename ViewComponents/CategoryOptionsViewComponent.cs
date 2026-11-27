using System.Security.Claims;
using GastoGuru.Services;
using Microsoft.AspNetCore.Mvc;

namespace GastoGuru.ViewComponents;

public class CategoryOptionsModel
{
    public List<string> Names { get; set; } = new List<string>();
    public string Selected { get; set; } = string.Empty;
}

// Renders only the <option> elements of the user's own categories.
public class CategoryOptionsViewComponent : ViewComponent
{
    private readonly CategoryService _categories;

    public CategoryOptionsViewComponent(CategoryService categories)
    {
        _categories = categories;
    }

    public IViewComponentResult Invoke(string? selected)
    {
        string userId = UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

        CategoryOptionsModel model = new CategoryOptionsModel();
        model.Names = _categories.GetNames(userId);
        model.Selected = selected ?? string.Empty;

        // If the selected category is not in the list (for example it was deleted), still show it
        if (model.Selected != string.Empty)
        {
            bool found = false;
            foreach (string name in model.Names)
            {
                if (name == model.Selected)
                {
                    found = true;
                }
            }
            if (!found)
            {
                model.Names.Add(model.Selected);
            }
        }

        return View(model);
    }
}
