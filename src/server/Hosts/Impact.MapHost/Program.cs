using Impact.Service.Contracts;
using Impact.Service.Hosting;
using Impact.Map;

return await ServiceHostRunner.RunAsync(ServiceKind.Map, args, new MapApplicationFactory());
