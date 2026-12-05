using System.Diagnostics;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed partial class Role
    {
        private sealed class JourneyMovie(string stem, long started, ClientCutsceneTiming timing)
        {
            internal string Stem { get; } = stem;
            internal long Started { get; } = started;
            internal ClientCutsceneTiming Timing { get; } = timing;
            internal Task Completion { get; set; } = Task.CompletedTask;
        }
        private sealed record JourneyMovieArm(ushort Token, Native Native);
        private readonly object journeyMovieGate = new();
        private readonly List<Task> journeyMovieTasks = new();
        private CancellationTokenSource? journeyMovieLifetime;
        private JourneyMovie? journeyMovie;
        private JourneyMovieArm? journeyMovieArm;
        private Task? journeyMovieUpdate;
        private Task? journeyMovieFault;

        internal void JourneyOpenCutsceneChannel()
        {
            lock(journeyMovieGate)
            {
                journeyMovieLifetime?.Cancel();
                journeyMovieLifetime?.Dispose();
                journeyMovieLifetime = new(); journeyMovie=null; journeyMovieFault=null;
                journeyMovieArm=null; journeyMovieUpdate=null;
            }
        }
        internal void ObserveJourneyCutscene(byte[] packet, Native native, ClientResourceCatalog resources)
        {
            var message=Id(packet);
            if(message is not (8155 or SceneClientTriggerPackets.RegisterMessage)) return;
            lock(journeyMovieGate)
            {
                if(journeyMovieFault is not null) return;
                try
                {
                    var reader=new PacketReader(packet); reader.U16();
                    if(message==SceneClientTriggerPackets.RegisterMessage)
                    {
                        var token=reader.U16(); reader.End();
                        // Current native1403BEBC0 owns one opaque token slot. It
                        // can be armed without playback and replaces the slot.
                        if(token==0)
                        {
                            journeyMovieArm=null;
                            journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="native-movie-zero-token-no-echo",
                                Map=map,Hex=Convert.ToHexString(packet) });
                            return;
                        }
                        journeyMovieArm=new(token,native);
                        if(journeyMovieUpdate is null || journeyMovieUpdate.IsCompleted)
                        {
                            journeyMovieUpdate=JourneyUpdateMovieArm(journeyMovieLifetime!.Token);
                            journeyMovieTasks.Add(journeyMovieUpdate);
                        }
                        journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="actual-movie-registration",
                            Map=map,Stem=journeyMovie?.Stem,Token=token,Hex=Convert.ToHexString(packet) });
                        return;
                    }
                    var stem=reader.String(); var mode=reader.U16(); reader.Byte(); reader.End();
                    // The native completion slot belongs to mode1 NewCutScene,
                    // not the separate event-camera modes 2/4.
                    if(mode is 2 or 4) return;
                    Require(mode==1 && stem.Contains("New",StringComparison.Ordinal),
                        $"Native movie mode/name has no qualified natural clock: mode={mode},stem={stem}.");
                    Require(journeyMovie is null || journeyMovie.Completion.IsCompletedSuccessfully,
                        "A second native mode1 movie arrived before the current playback completed.");
                    var timing=new ClientCutsceneTimingCatalog(resources).Get(stem);
                    _=timing.NaturalDuration; // Nonzero start/repeat retains an explicit unsupported diagnostic.
                    var movie=new JourneyMovie(stem,Stopwatch.GetTimestamp(),timing);
                    journeyMovie=movie;
                    movie.Completion=JourneyFinishMovie(movie,journeyMovieLifetime!.Token);
                    journeyMovieTasks.Add(movie.Completion);
                    journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="actual-movie-start",Map=map,
                        Stem=stem,Mode=mode,timing.TimeLengthSeconds,timing.StartTimeRaw,timing.RepeatStartTimeRaw,
                        timing.PayloadSha256,Hex=Convert.ToHexString(packet),
                        Boundary="Native protocol simulation waits canonical natural duration; GUI rendering is not asserted." });
                }
                catch(Exception error)
                {
                    journeyMovieArm=null;
                    journeyMovieFault=Task.FromException(error);
                    journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="movie-driver-diagnostic",Map=map,
                        Message=message,Error=error.Message,Hex=Convert.ToHexString(packet) });
                }
            }
        }
        private async Task JourneyFinishMovie(JourneyMovie movie, CancellationToken cancellation)
        {
            var remaining=movie.Timing.NaturalDuration-Stopwatch.GetElapsedTime(movie.Started);
            if(remaining>TimeSpan.Zero) await Task.Delay(remaining,cancellation);
            cancellation.ThrowIfCancellationRequested();
            var elapsed=Stopwatch.GetElapsedTime(movie.Started);
            Require(elapsed>=movie.Timing.NaturalDuration,"Native movie completion would precede its canonical natural end.");
            journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="actual-movie-natural-completion",Map=map,
                movie.Stem,Seconds=elapsed.TotalSeconds,movie.Timing.PayloadSha256,
                Boundary="Canonical playback ended. Only an actual S37838 arm authorizes C30079." });
            Console.WriteLine($"Journey natural movie completion stem={movie.Stem}; actualSeconds={elapsed.TotalSeconds:F3}.");
        }
        private async Task JourneyUpdateMovieArm(CancellationToken cancellation)
        {
            // Main update140325810 advances playback before1403C2F60 checks
            // the armed slot. An absent or already stopped movie is eligible
            // on the next update; no registration or token is synthesized.
            await Task.Yield();
            while(true)
            {
                JourneyMovie? movie;
                lock(journeyMovieGate) movie=journeyMovie;
                if(movie is not null) await movie.Completion;
                cancellation.ThrowIfCancellationRequested();
                JourneyMovieArm? arm;
                lock(journeyMovieGate)
                {
                    if(!ReferenceEquals(movie,journeyMovie)) continue;
                    arm=journeyMovieArm;
                    journeyMovieArm=null;
                    if(arm is null) { journeyMovieUpdate=null; return; }
                }
                await arm.Native.Send(new PacketWriter(SceneClientTriggerPackets.CompleteMessage).U16(arm.Token).Build());
                journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="actual-movie-trigger-completion",Map=map,
                    Stem=movie?.Stem,arm.Token,PlaybackObserved=movie is not null,
                    Boundary="C30079 echoes only the actual S37838 single-slot token after mode1 playback is stopped." });
                Console.WriteLine($"Journey actual movie trigger completion stem={movie?.Stem ?? "<no playback>"}; token={arm.Token}.");
            }
        }
        private async Task<bool> JourneyAwaitCutscene()
        {
            var blocked=false;
            while(true)
            {
                Task? playback, update, fault;
                lock(journeyMovieGate) { playback=journeyMovie?.Completion; update=journeyMovieUpdate; fault=journeyMovieFault; }
                var pending=new[] {playback,update,fault}.OfType<Task>().ToArray();
                if(pending.Length==0) return blocked;
                blocked|=pending.Any(task => !task.IsCompleted);
                await Task.WhenAll(pending);
                lock(journeyMovieGate)
                    if(ReferenceEquals(playback,journeyMovie?.Completion) && ReferenceEquals(update,journeyMovieUpdate)
                        && ReferenceEquals(fault,journeyMovieFault)) return blocked;
            }
        }
        internal async Task StopJourneyCutscenes()
        {
            Task[] pending;
            lock(journeyMovieGate) { journeyMovieLifetime?.Cancel(); pending=journeyMovieTasks.ToArray(); }
            try { await Task.WhenAll(pending); }
            catch(Exception error) when(error is OperationCanceledException || pending.Any(task => task.IsFaulted))
            {
                journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="movie-driver-channel-closed",Map=map,
                    Error=error.Message,Faulted=pending.Count(task => task.IsFaulted) });
            }
            lock(journeyMovieGate) { journeyMovieLifetime?.Dispose(); journeyMovieLifetime=null; }
        }
    }
}
