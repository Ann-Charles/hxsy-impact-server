using Impact.Server.Persistence;

namespace Impact.Server.Protocol;

public static class GuildPackets
{
    // Authoritative no-membership state, current Family apply mode4.
    public static byte[] None() => new PacketWriter(31656).Byte(4).Build();
    // .63 Zone general input14038DAC0/type4 -> C38751.
    public const ushort CreateMessage = 38751;
    public const ushort UpdateMessage = 23444;
    // .63 38C1C0/35A840, word141763180: kind, two u32, two strings.
    public static GuildUpdate ReadUpdate(PacketReader reader,long now)
    {
        var value=new GuildUpdate(reader.Byte(),reader.U32(),reader.U32(),reader.String(),reader.String(),now);
        reader.End();return value;
    }
    public static string ReadCreate(PacketReader reader)
    {
        var kind=reader.Byte(); var name=reader.String(); reader.End();
        if(kind!=4) throw new InvalidDataException("guild-input-kind-unavailable");
        return name;
    }
    // .63 registry1411AA029, factory14118E6A0 / reader14118B450,
    // dispatch1411AD7F0 -> bridge14044EEA0. Layout adopted from
    // V18 family_initial.go and rechecked against the current mode0 reader.
    public static byte[] Initial(GuildSnapshot guild,uint viewer,ushort map,bool online=true)
    {
        var metadata=guild.Metadata.Freeze();
        var packet=new PacketWriter(51555).Byte(0).U16(0).U32(guild.Id).U32(guild.CreatedUtcSeconds)
            .String(guild.Name).Byte(1).Raw(new byte[16]).U32(viewer).U32(0).U32(uint.MaxValue)
            .U16(ushort.MaxValue).String(metadata.Notice).String(metadata.Info).Raw(new byte[58]).U16(0).U16(0)
            .U16(checked((ushort)guild.Members.Count));
        foreach(var member in guild.Members)
            packet.U32(member.Id).U32(0).String(member.Name).U16(member.Level).Raw(new byte[12])
                .U16(member.Id==viewer?map:(ushort)0).Byte(member.Id==viewer&&online?(byte)1:(byte)0)
                .U16(1).Byte(member.Rank).U16(0).Raw(new byte[8]).String("").String("").Raw(new byte[24]);
        // Current DAC0F0 copies the level1 pair, then dereferences the first
        // title without an empty-vector guard. DACF90 indexes privileges0..13.
        // These are required native state, not optional opaque reset tails.
        // Local level1 guild policy: leader and member; command rights belong
        // to rank1 (bit0). Actual mutations still require Archive authority.
        packet.U16(checked((ushort)metadata.RankTitles.Count));
        foreach(var title in metadata.RankTitles)packet.String(title);
        packet.U16(checked((ushort)metadata.Privileges.Count));
        foreach(var permission in metadata.Privileges)packet.U32(permission);
        return packet.Build();
    }
    public static string Failure(Exception error)=>(error as GuildOperationException)?.Error switch
    {
        GuildError.InvalidName=>"公会名称不可用，请使用 1 至 16 个有效字符。",
        GuildError.LevelRequired=>"创建公会需要角色达到 20 级。",
        GuildError.InsufficientFunds=>"创建公会需要 10 金，当前金额不足。",
        GuildError.AlreadyMember=>"你已经加入了公会，请打开公会界面查看。",
        GuildError.NameOrMembershipExists=>"公会名称已被使用，或角色已加入公会。",
        GuildError.NotMember=>"你尚未加入公会，无法保存公会设置。",
        GuildError.LeaderRequired=>"只有会长可以保存公会公告和权限设置。",
        GuildError.InvalidUpdate=>"公会设置不符合规则：公告最多1024字节，权限须保留会长权限；本次修改未保存。",
        _=>"公会操作未完成，请稍后重试。"
    };
}
