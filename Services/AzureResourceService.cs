using Azure;
using Azure.Identity;
using Azure.ResourceManager;
using Azure.ResourceManager.Resources;
using Azure.ResourceManager.Compute;
using Azure.ResourceManager.Monitor;
using Azure.ResourceManager.Monitor.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Cloud.Services
{
    public class AzureResourceService
    {
        private readonly ArmClient _armClient;
        private readonly string _subscriptionId;

        public AzureResourceService(string subscriptionId)
        {
            _subscriptionId = subscriptionId;
            _armClient = new ArmClient(new DefaultAzureCredential());
        }

        /// <summary>
        /// Fetch all resource groups in the subscription
        /// </summary>
        public async Task<List<ResourceGroupItem>> GetResourceGroupsAsync()
        {
            var result = new List<ResourceGroupItem>();

            try
            {
                SubscriptionResource subscription = await _armClient.GetDefaultSubscriptionAsync();
                ResourceGroupCollection resourceGroups = subscription.GetResourceGroups();

                await foreach (ResourceGroupResource resourceGroup in resourceGroups.GetAllAsync())
                {
                    result.Add(new ResourceGroupItem
                    {
                        Name = resourceGroup.Data.Name,
                        Location = resourceGroup.Data.Location.ToString(),
                        ResourceCount = await GetResourceCountAsync(resourceGroup.Data.Name)
                    });
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error fetching resource groups: {ex.Message}");
            }

            return result;
        }

        /// <summary>
        /// Fetch all resources inside a specific resource group with their types and status
        /// </summary>
        public async Task<List<ResourceItem>> GetResourcesAsync(string resourceGroupName)
        {
            var result = new List<ResourceItem>();

            try
            {
                SubscriptionResource subscription = await _armClient.GetDefaultSubscriptionAsync();
                ResourceGroupCollection resourceGroups = subscription.GetResourceGroups();
                ResourceGroupResource resourceGroup = await resourceGroups.GetAsync(resourceGroupName);

                // Get all resources in the resource group
                await foreach (GenericResource resource in resourceGroup.GetGenericResourcesAsync())
                {
                    var resourceItem = new ResourceItem
                    {
                        Name = resource.Data.Name,
                        Type = resource.Data.ResourceType.ToString(),
                        Location = resource.Data.Location.ToString(),
                        Status = "Available",
                        StatusType = "success"
                    };

                    result.Add(resourceItem);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error fetching resources: {ex.Message}");
            }

            return result;
        }

        /// <summary>
        /// Get resource count for a resource group
        /// </summary>
        private async Task<int> GetResourceCountAsync(string resourceGroupName)
        {
            try
            {
                var resources = await GetResourcesAsync(resourceGroupName);
                return resources.Count;
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>
        /// Get resource group insights and metrics with status
        /// </summary>
        public async Task<ResourceGroupInsights> GetResourceGroupInsightsAsync(string resourceGroupName)
        {
            var resources = await GetResourcesAsync(resourceGroupName);

            var insights = new ResourceGroupInsights
            {
                ResourceGroupName = resourceGroupName,
                Resources = resources,
                Metrics = new List<ResourceMetric>(),
                StatusSummary = new ResourceStatusSummary
                {
                    TotalResources = resources.Count,
                    HealthyResources = resources.Count(r => r.StatusType == "success"),
                    WarningResources = resources.Count(r => r.StatusType == "warning"),
                    ErrorResources = resources.Count(r => r.StatusType == "danger"),
                    UnknownResources = resources.Count(r => r.StatusType == "secondary")
                }
            };

            return insights;
        }

        /// <summary>
        /// Get overall subscription health summary
        /// </summary>
        public async Task<SubscriptionHealth> GetSubscriptionHealthAsync()
        {
            var resourceGroups = await GetResourceGroupsAsync();
            var allResources = new List<ResourceItem>();

            foreach (var rg in resourceGroups)
            {
                var resources = await GetResourcesAsync(rg.Name);
                allResources.AddRange(resources);
            }

            return new SubscriptionHealth
            {
                TotalResourceGroups = resourceGroups.Count,
                TotalResources = allResources.Count,
                HealthyResources = allResources.Count(r => r.StatusType == "success"),
                WarningResources = allResources.Count(r => r.StatusType == "warning"),
                ErrorResources = allResources.Count(r => r.StatusType == "danger"),
                UnknownResources = allResources.Count(r => r.StatusType == "secondary")
            };
        }

        /// <summary>
        /// Get CPU metrics for a specific VM using Azure Monitor Metrics API
        /// </summary>
        public async Task<List<CpuMetric>> GetCpuMetricsAsync(string vmName)
        {
            var result = new List<CpuMetric>();

            try
            {
                Console.WriteLine($"Getting CPU metrics for VM: {vmName}");

                // Get the VM resource
                SubscriptionResource subscription = await _armClient.GetDefaultSubscriptionAsync();

                await foreach (VirtualMachineResource vm in subscription.GetVirtualMachinesAsync())
                {
                    if (vm.Data.Name.Equals(vmName, StringComparison.OrdinalIgnoreCase))
                    {
                        Console.WriteLine($"Found VM: {vm.Data.Name} in {vm.Data.Id.ResourceGroupName}");

                        // Use the correct Metrics API approach
                        var metricsClient = new MonitorManagementClient(_subscriptionId, new DefaultAzureCredential());

                        // Get metrics for the last 24 hours with 15-minute intervals
                        var response = await metricsClient.Metrics.ListAsync(
                            resourceUri: vm.Id.ToString(),
                            timespan: TimeSpan.FromHours(24).ToString(),
                            interval: TimeSpan.FromMinutes(15).ToString(),
                            metricnames: "Percentage CPU",
                            aggregation: "Average"
                        );

                        Console.WriteLine($"Metrics API response received with {response.Value.Count} metrics");

                        foreach (var metric in response.Value)
                        {
                            Console.WriteLine($"Processing metric: {metric.Name.Value}");

                            foreach (var timeSeries in metric.Timeseries)
                            {
                                foreach (var point in timeSeries.Data)
                                {
                                    if (point.TimeStamp.HasValue && point.Average.HasValue)
                                    {
                                        result.Add(new CpuMetric
                                        {
                                            Timestamp = point.TimeStamp.Value,
                                            Value = point.Average.Value
                                        });
                                        Console.WriteLine($"Added metric: {point.TimeStamp.Value} - {point.Average.Value}%");
                                    }
                                }
                            }
                        }

                        Console.WriteLine($"Retrieved {result.Count} real CPU metrics for {vmName}");
                        break;
                    }
                }

                if (result.Count == 0)
                {
                    Console.WriteLine($"No real metrics found for VM: {vmName}");
                    throw new Exception($"No CPU metrics available for VM '{vmName}'. The VM might be stopped, deallocated, or metrics collection might not be enabled.");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error getting real CPU metrics for {vmName}: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                throw; // Re-throw to see the exact error
            }

            return result.OrderByDescending(m => m.Timestamp).ToList();
        }

        /// <summary>
        /// Test Azure connectivity and metrics access
        /// </summary>
        public async Task<string> TestMetricsAccessAsync()
        {
            var results = new List<string>();

            try
            {
                // Test Resource Manager access
                results.Add("Testing Azure Resource Manager access...");
                var subscription = await _armClient.GetDefaultSubscriptionAsync();
                var resourceGroups = await GetResourceGroupsAsync();
                results.Add($"✅ Resource Manager: SUCCESS - Found {resourceGroups.Count} resource groups");

                // Test Metrics API access
                results.Add("Testing Azure Monitor Metrics API access...");

                // Find first VM to test
                VirtualMachineResource testVm = null;
                await foreach (var vm in subscription.GetVirtualMachinesAsync())
                {
                    testVm = vm;
                    break;
                }

                if (testVm != null)
                {
                    results.Add($"Found VM to test: {testVm.Data.Name}");
                    var testMetrics = await GetCpuMetricsAsync(testVm.Data.Name);
                    results.Add($"✅ Metrics API: SUCCESS - Retrieved {testMetrics.Count} real metrics for {testVm.Data.Name}");
                }
                else
                {
                    results.Add("❌ Metrics API: No VMs found to test");
                }

                return string.Join("\n", results);
            }
            catch (Exception ex)
            {
                return $"❌ Test failed: {ex.Message}";
            }
        }
    }

    // Model classes
    public class ResourceGroupItem
    {
        public string Name { get; set; }
        public string Location { get; set; }
        public int ResourceCount { get; set; }
    }

    public class ResourceItem
    {
        public string Name { get; set; }
        public string Type { get; set; }
        public string Location { get; set; }
        public string Status { get; set; }
        public string StatusType { get; set; }
    }

    public class ResourceGroupInsights
    {
        public string ResourceGroupName { get; set; }
        public List<ResourceItem> Resources { get; set; } = new List<ResourceItem>();
        public List<ResourceMetric> Metrics { get; set; } = new List<ResourceMetric>();
        public ResourceStatusSummary StatusSummary { get; set; }
    }

    public class ResourceStatusSummary
    {
        public int TotalResources { get; set; }
        public int HealthyResources { get; set; }
        public int WarningResources { get; set; }
        public int ErrorResources { get; set; }
        public int UnknownResources { get; set; }
    }

    public class SubscriptionHealth
    {
        public int TotalResourceGroups { get; set; }
        public int TotalResources { get; set; }
        public int HealthyResources { get; set; }
        public int WarningResources { get; set; }
        public int ErrorResources { get; set; }
        public int UnknownResources { get; set; }
    }

    public class ResourceMetric
    {
        public string ResourceName { get; set; }
        public string ResourceType { get; set; }
        public double AverageCpu { get; set; }
        public double MaxCpu { get; set; }
        public double MinCpu { get; set; }
        public DateTimeOffset Timestamp { get; set; }
    }

    public class CpuMetric
    {
        public DateTimeOffset Timestamp { get; set; }
        public double Value { get; set; }
    }
}