using RuleCraft.Wms.Host;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddRuleCraftHost(builder.Configuration);

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();
app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
// 内嵌规则设计器页面（gzip 嵌入资源，见 DesignerPageEndpoints）：/rulecraft/designer
DesignerPageEndpoints.Map(app);

app.Run();
