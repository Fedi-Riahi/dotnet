using Cloud.Services;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace Cloud.Controllers
{
    public class HomeController : Controller
    {
        private readonly AzureResourceService _azureService;

        public HomeController(AzureResourceService azureService)
        {
            _azureService = azureService;
        }

        // Main page: list all resource groups with stats
        public async Task<IActionResult> Index()
        {
            var resourceGroups = await _azureService.GetResourceGroupsAsync();
            var subscriptionHealth = await _azureService.GetSubscriptionHealthAsync();
            ViewBag.SubscriptionHealth = subscriptionHealth;
            return View(resourceGroups);
        }

        // Show detailed insights for a specific resource group
        public async Task<IActionResult> Insights(string name)
        {
            if (string.IsNullOrEmpty(name))
                return RedirectToAction("Index");

            var insights = await _azureService.GetResourceGroupInsightsAsync(name);
            return View(insights);
        }

        // Show resources in a resource group
        public async Task<IActionResult> Resources(string name)
        {
            if (string.IsNullOrEmpty(name))
                return RedirectToAction("Index");

            var resources = await _azureService.GetResourcesAsync(name);
            ViewBag.ResourceGroupName = name;
            return View(resources);
        }



        // Display CPU metrics for a specific VM
        public async Task<IActionResult> Metrics(string resourceName)
        {
            if (string.IsNullOrEmpty(resourceName))
                return RedirectToAction("Index");

            var metrics = await _azureService.GetCpuMetricsAsync(resourceName);
            ViewBag.ResourceName = resourceName;
            return View(metrics);
        }

        // Subscription health overview
        public async Task<IActionResult> Health()
        {
            var health = await _azureService.GetSubscriptionHealthAsync();
            return View(health);
        }

        // Test metrics connection
        public async Task<IActionResult> TestMetrics()
        {
            try
            {
                var testResult = await _azureService.TestMetricsAccessAsync();
                ViewBag.TestResult = testResult;
                return View();
            }
            catch (Exception ex)
            {
                ViewBag.TestResult = $"Test failed with exception: {ex.Message}";
                return View();
            }
        }

    }
}