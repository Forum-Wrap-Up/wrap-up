using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using ForumWrapUp.Web.Models;

namespace ForumWrapUp.Web.Controllers;

public class HomeController : Controller
{
    public IActionResult Index()
    {
        if (Request.Path != "/")
            return RedirectPermanent("/");

        return View();
    }

    public IActionResult Privacy()
    {
        if (Request.Path != "/informativa-privacy")
            return RedirectToRoutePermanent("privacy");

        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
