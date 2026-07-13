using N2kSim.Core.Instruments;
using N2kSim.Demo;

var builder = WebApplication.CreateBuilder(args);
if (string.IsNullOrWhiteSpace(builder.Configuration["urls"]))
    builder.WebHost.UseUrls("http://127.0.0.1:5180");

var gatewayPort = builder.Configuration.GetValue<int?>("gateway-port") ?? 2597;
if (gatewayPort is < 1 or > 65535)
    throw new InvalidOperationException("gateway-port must be between 1 and 65535.");

builder.Services.AddSingleton(new DemoOptions(gatewayPort));
builder.Services.AddSingleton<InstrumentState>();
builder.Services.AddSingleton<GatewayStatusState>();
builder.Services.AddSingleton<WebSocketClients>();
builder.Services.AddHostedService<TcpGatewayService>();

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseWebSockets();

app.MapGet("/api/fields", () => InstrumentCatalog.All);
app.MapGet("/api/status", (GatewayStatusState status, WebSocketClients clients) =>
    status.Snapshot(clients.Count));
app.Map("/ws", async context =>
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }

    var socket = await context.WebSockets.AcceptWebSocketAsync();
    var clients = context.RequestServices.GetRequiredService<WebSocketClients>();
    var state = context.RequestServices.GetRequiredService<InstrumentState>();
    var status = context.RequestServices.GetRequiredService<GatewayStatusState>();
    await clients.HandleAsync(socket, state, status, context.RequestAborted);
});

app.Lifetime.ApplicationStarted.Register(() =>
{
    Console.WriteLine($"Display dashboard: {string.Join(", ", app.Urls)}");
    Console.WriteLine($"Simulated BST gateway: 127.0.0.1:{gatewayPort}");
});

await app.RunAsync();
