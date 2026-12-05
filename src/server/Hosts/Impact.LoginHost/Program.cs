using Impact.Service.Contracts;
using Impact.Service.Hosting;
using Impact.Login;

return await ServiceHostRunner.RunAsync(ServiceKind.Login, args, new LoginServiceApplicationFactory());
