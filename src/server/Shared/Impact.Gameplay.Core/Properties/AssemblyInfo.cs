using System.Runtime.CompilerServices;

// Compile-time reuse of existing algorithms does not confer runtime ownership.
[assembly: InternalsVisibleTo("Impact.Game")]
[assembly: InternalsVisibleTo("Impact.Map")]
[assembly: InternalsVisibleTo("Impact.Server")]
[assembly: InternalsVisibleTo("Impact.Server.Tests")]
[assembly: InternalsVisibleTo("Impact.PersistenceHost")]
