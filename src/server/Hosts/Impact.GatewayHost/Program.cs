using Impact.Service.Contracts;
using Impact.Service.Hosting;
using Impact.Gateway;

return await ServiceHostRunner.RunAsync(ServiceKind.Gateway, args, new GatewayApplicationFactory());
