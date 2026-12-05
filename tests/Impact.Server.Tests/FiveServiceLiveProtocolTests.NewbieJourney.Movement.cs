using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using System.Buffers.Binary;
using System.Diagnostics;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed partial class Role
    {
        private ClientSceneCatalog? journeyScenes;
        private ClientResourceCatalog? journeyResources;
        internal uint journeyMovementEpoch;
        private string? journeyCollisionState;
        private SceneCollisionMap? JourneyCurrentCollision()
        {
            var definition = journeyScenes?.GetMap(map);
            var collision = definition?.Collision;
            if (collision is null || journeyResources is null) return collision;
            var words = journeyResources.GetSceneSection(definition!.SceneKey,"dynamic_block").SelectMany(r => r.Fields).ToArray();
            if (words.Length == 0) return collision;
            var active = new List<SceneCollisionPatch>(); var sourceIds = new List<uint>(); var activeIds = new List<uint>();
            var index = 0;
            int Number() => int.Parse(words[index++],System.Globalization.CultureInfo.InvariantCulture);
            while(index < words.Length)
            {
                var id = checked((uint)Number()); var x0=Number(); var x1=Number(); var y0=Number(); var y1=Number();
                var width=x1-x0; var height=y1-y0; var cells=new bool[checked(width*height)];
                for(var n=0;n<cells.Length;n++) cells[n]=Number()!=0;
                var placement = definition.Biology.SingleOrDefault(p => p.ClientId == id);
                // This driver has no native state association for an unrelated
                // patch. Retain the production conservative map in that case.
                if (placement is null) return collision;
                sourceIds.Add(id);
                var present = partyActorBiology.Any(p => p.Value == placement.BiologyClientId
                    && partyTargetPositions.TryGetValue(p.Key,out var at)
                    && Math.Abs(at.X-placement.X)<1 && Math.Abs(at.Y-placement.Y)<1);
                if (present) { active.Add(new(id,x0,y0,width,height,cells)); activeIds.Add(id); }
            }
            var signature=$"map={map};canonical={string.Join(',',sourceIds)};native-active={string.Join(',',activeIds)}";
            if(journeyCollisionState!=signature)
            {
                journeyCollisionState=signature;
                journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="client-route-dynamic-state",Map=map,
                    CanonicalPlacementIds=sourceIds,NativeActivePlacementIds=activeIds,
                    Boundary="Native AOI birth/removal selects associated current placement patches; main and auxiliary hard collision retained." });
                Console.WriteLine("Journey collision planner "+signature);
            }
            return new(collision.Grid,collision.Auxiliary,active);
        }
        private Task JourneyMoveGateway(SceneGateway gateway, string phase) => JourneyMove(gateway.Center,phase,gateway);
        private async Task JourneyMovePoint(ScenePoint destination, string phase, SceneGateway? gateway=null)
        {
            await JourneyAwaitCutscene();
            await JourneyWaitControls(CandidateEffectControl.NoMove);
            Require(journeyMovementSpeed>0,"Native movement lacks its observed own-player speed; no artificial speed substituted.");
            var initialDistance=Math.Sqrt(Math.Pow(destination.X-x,2)+Math.Pow(destination.Y-y,2));
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45+initialDistance/journeyMovementSpeed*2));
            var started=Stopwatch.GetTimestamp(); var previous=started; var reports=0;
            while(true)
            {
                if(await JourneyAwaitCutscene())
                {
                    // Movie time is not walking time; an actual playback pause
                    // must never turn into a large post-movie position step.
                    previous=Stopwatch.GetTimestamp();
                    deadline.CancelAfter(TimeSpan.FromSeconds(45+Math.Sqrt(Math.Pow(destination.X-x,2)
                        +Math.Pow(destination.Y-y,2))/journeyMovementSpeed*2));
                }
                if(await JourneyWaitControls(CandidateEffectControl.NoMove)) previous=Stopwatch.GetTimestamp();
                var dx=destination.X-x; var dy=destination.Y-y;
                var distance=MathF.Sqrt(dx*dx+dy*dy);
                if(distance>.005f) await Task.Delay(TimeSpan.FromSeconds(Math.Min(.2,distance/journeyMovementSpeed)),deadline.Token);
                var now=Stopwatch.GetTimestamp(); var elapsed=(float)Stopwatch.GetElapsedTime(previous,now).TotalSeconds; previous=now;
                var amount=distance<=.005f?0:Math.Min(distance,journeyMovementSpeed*elapsed);
                var source=distance<=.005f?new ScenePoint(x,y):new ScenePoint(x+dx/distance*amount,y+dy/distance*amount);
                var collision=JourneyCurrentCollision();
                Require(collision?.ClipMove(new(x,y),source).Blocked!=true,"Native timed movement encountered a new hard/dynamic barrier; route must be replanned.");
                using var acknowledgement = zone!.Observe(packet => Id(packet) == MovementPackets.PositionResetMessage
                    || Id(packet) == MovementPackets.PositionAcknowledgementMessage && packet.Length == 14
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == Character.Id,8);
                var epoch=journeyMovementEpoch;
                await zone.Send(new PacketWriter(MovementRequests.MoveMessage).U32(BitConverter.SingleToUInt32Bits(source.X))
                    .U32(BitConverter.SingleToUInt32Bits(source.Y)).U32(BitConverter.SingleToUInt32Bits(destination.X))
                    .U32(BitConverter.SingleToUInt32Bits(destination.Y)).U16(0).U16(0).U16(0).U32(epoch).Build());
                reports++;
                var result=(await acknowledgement.ReadAsync(deadline.Token)).Payload;
                var accepted=Id(result)==MovementPackets.PositionAcknowledgementMessage;
                var offset=accepted?6:2;
                x=BitConverter.ToSingle(result,offset); y=BitConverter.ToSingle(result,offset+4);
                if(!accepted) journeyMovementEpoch=BinaryPrimitives.ReadUInt32LittleEndian(result.AsSpan(10));
                if(accepted && (gateway?.Contains(new(x,y))==true || Math.Abs(x-destination.X)<.01f && Math.Abs(y-destination.Y)<.01f))
                {
                    journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="timed-native-route",Map=map,Phase=phase,
                        Destination=destination,Actual=new ScenePoint(x,y),Distance=initialDistance,Seconds=Stopwatch.GetElapsedTime(started).TotalSeconds,
                        Reports=reports,ObservedSpeed=journeyMovementSpeed,Epoch=journeyMovementEpoch });
                    return;
                }
                if(!accepted) Console.WriteLine($"Journey movement reset phase={phase}; epoch={epoch}->{journeyMovementEpoch}; actual={x},{y}.");
            }
        }
        private async Task JourneyMove(ScenePoint destination, string phase, SceneGateway? gateway = null)
        {
            await JourneyAwaitCutscene();
            var collision = JourneyCurrentCollision();
            var from = new ScenePoint(x, y);
            if (gateway?.Contains(from) == true)
            { await JourneyMovePoint(from,phase,gateway); return; }
            if (collision is null || !collision.ClipMove(from, destination).Blocked)
            { await JourneyMovePoint(destination, phase,gateway); return; }
            var grid = collision.Grid;
            (int X, int Y) Cell(ScenePoint p) => ((int)MathF.Floor((p.X - grid.OriginX) * 2), (int)MathF.Floor((p.Y - grid.OriginY) * 2));
            ScenePoint Point((int X,int Y) p) => new(grid.OriginX + p.X * .5f + .25f, grid.OriginY + p.Y * .5f + .25f);
            var start = Cell(from); var goal = Cell(destination);
            Require(!collision.IsBlocked(from), "Native movement source is blocked; no client bypass.");
            if (gateway is null && collision.IsBlocked(destination))
            {
                var options = Enumerable.Range(-4,9).SelectMany(dx => Enumerable.Range(-4,9).Select(dy => (X:goal.X+dx,Y:goal.Y+dy)))
                    .Where(p => !collision.IsBlocked(Point(p)))
                    .OrderBy(p => Math.Pow(Point(p).X-destination.X,2)+Math.Pow(Point(p).Y-destination.Y,2)).ToArray();
                Require(options.Length != 0, "Canonical objective has no reachable nearby collision cell.");
                goal = options[0]; destination = Point(goal);
            }
            var frontier = new PriorityQueue<(int X,int Y),double>(); frontier.Enqueue(start,0);
            var costs = new Dictionary<(int X,int Y),double> { [start] = 0 };
            var previous = new Dictionary<(int X,int Y),(int X,int Y)>();
            var closed = new HashSet<(int X,int Y)>();
            var reached = false;
            while (frontier.TryDequeue(out var current,out _) && closed.Count < 250000)
            {
                if (!closed.Add(current)) continue;
                if (gateway is not null ? gateway.Contains(Point(current)) : current == goal)
                { goal=current; if(gateway is not null) destination=Point(current); reached=true; break; }
                for (var dx=-1;dx<=1;dx++) for(var dy=-1;dy<=1;dy++)
                {
                    if (dx==0 && dy==0) continue;
                    var next = (X:current.X+dx,Y:current.Y+dy);
                    if (closed.Contains(next) || next.X<0 || next.Y<0 || next.X>=grid.Width*2 || next.Y>=grid.Height*2
                        || collision.IsBlocked(Point(next)) || collision.ClipMove(Point(current),Point(next)).Blocked) continue;
                    var cost = costs[current] + Math.Sqrt(dx*dx+dy*dy);
                    if (costs.TryGetValue(next,out var old) && old<=cost) continue;
                    costs[next]=cost; previous[next]=current;
                    var hx=goal.X-next.X; var hy=goal.Y-next.Y;
                    var heuristic = gateway is null ? Math.Sqrt((double)hx*hx+(double)hy*hy)
                        : Math.Max(0,Math.Sqrt((double)hx*hx+(double)hy*hy)-gateway.Radius*2);
                    frontier.Enqueue(next,cost+heuristic);
                }
            }
            Require(reached, $"Native client route unavailable in current collision map {map}; expanded={closed.Count},gateway={gateway?.Id}.");
            var cells = new List<(int X,int Y)> {goal};
            while (cells[^1]!=start) cells.Add(previous[cells[^1]]);
            cells.Reverse(); var path = cells.Select(Point).Append(destination).ToArray();
            for (var index=0;index<path.Length;)
            {
                var end=index;
                while (end+1<path.Length && !collision.ClipMove(new(x,y),path[end+1]).Blocked) end++;
                await JourneyMovePoint(path[end], phase+"/route",gateway); index=end+1;
                if(gateway?.Contains(new(x,y))==true) return;
            }
        }
    }
}
