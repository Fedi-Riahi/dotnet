using Cloud.Services;

var builder = WebApplication.CreateBuilder(args);

// Replace with your actual Azure Subscription ID
string subscriptionId = "9a6f05b5-cd05-4072-bf07-193d21ca9859";

// Using Metrics API now - workspaceId is optional
builder.Services.AddSingleton(sp => new AzureResourceService(subscriptionId));
builder.Services.AddControllersWithViews();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();