using ContractRadar.Worker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddHttpClient<ProcurementClient>(client =>
{
    client.BaseAddress = new Uri("https://www.find-tender.service.gov.uk/");
    client.Timeout = TimeSpan.FromSeconds(60);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("ContractRadar/0.1 (+https://github.com/JesseDodoo/ContractRadar)");
});
builder.Services.AddSingleton<NoticeStore>();
builder.Services.AddHostedService<IngestionWorker>();

await builder.Build().RunAsync();
