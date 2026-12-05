using Impact.Service.Contracts;
using Impact.Service.Hosting;
using Impact.Game;

return await ServiceHostRunner.RunAsync(ServiceKind.Game, args, new GameApplicationFactory());
