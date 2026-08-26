using CognitiveLoad.TrackingAgent;
using CognitiveLoad.TrackingAgent.Configuration;

var builder = Host.CreateApplicationBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(options => options.TimestampFormat = "yyyy-MM-dd HH:mm:ss ");
builder.Logging.AddDebug();

builder.Services
    .AddOptions<TrackingAgentOptions>()
    .Bind(builder.Configuration.GetSection(TrackingAgentOptions.SectionName))
    .Validate(
        options => !string.IsNullOrWhiteSpace(options.AgentId)
            && Uri.TryCreate(options.ApiBaseUrl, UriKind.Absolute, out _),
        "TrackingAgent requires a non-empty AgentId and an absolute ApiBaseUrl.")
    .ValidateOnStart();

builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
