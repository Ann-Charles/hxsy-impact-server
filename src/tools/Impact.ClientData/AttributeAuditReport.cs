using System.Text;
using System.Text.Json;
using Impact.Server.Persistence.ClientData;

internal static class AttributeAuditReport
{
    internal static string Render(ClientPlayerAttributeCatalog catalog, PlayerAttributeEffectInventory effects)
    {
        var text = new StringBuilder();
        text.AppendLine("# 当前 Impact 属性目录（工具生成）\n");
        text.AppendLine("版本：18.0.1.58；模块：game.bin；基址：0x140000000。\n");
        text.AppendLine($"游戏 SHA-256：`{ClientPlayerAttributeCatalog.CurrentGameSha256}`。\n");
        text.AppendLine($"资源索引 SHA-256：`{ClientPlayerAttributeCatalog.CurrentPackageIndexSha256}`。\n");
        text.AppendLine($"中文名称来源：`{catalog.TextSource.Name}`，表 SHA-256 `{catalog.TextSource.Sha256}`，资源键 `{catalog.TextSource.ResourceHash}`。\n");
        text.AppendLine($"本轮登记 {catalog.NativeSlots.Count} 个自身属性浮点缓存槽位、266 个面板逻辑项、14 个已存在消费者的基础/核心通道、27 个语义待映射的浮点通道，共 {catalog.Definitions.Count} 个逻辑定义。槽位、显示项、业务通道不等同于已接通的战斗属性数量。\n");
        text.AppendLine("NativeKey 只是缓存入口；显示值可能由多个字段计算，不能直接充当最终战斗值。面板通道的单位、宏映射、叠加规则、取整和公式尚未全面确认，ConsumerQualified=false。\n");
        text.AppendLine("## 逻辑定义\n");
        text.AppendLine("| 定义 ID | 当前客户端名称 | 文本 ID | 缓存键 | 阶段分类 | 单位 | 条件 | 条件已映射 | 已有消费者资格 |\n| --- | --- | --- | --- | --- | --- | --- | --- | --- |");
        foreach (var d in catalog.Definitions)
            text.AppendLine($"| {d.Id} | {Escape(d.Name ?? "名称不适用或缺失；见诊断")} | {d.TextId} | {d.NativeKey} | {d.Stage} | {d.Unit} | {Escape(JsonSerializer.Serialize(d.Condition))} | {d.ConditionsQualified} | {d.ConsumerQualified} |");
        text.AppendLine("\n## 缓存入口\n");
        text.AppendLine("证据：S57191 桥接0x140415A50；自身actor ID匹配后写PlayerData。此处只收录1059..1356属性浮点区域，不把低编号角色状态控制键计为属性。1115到缓存另乘0.01；显示格式换算另行处理。\n");
        text.AppendLine("| S57191键 | PlayerData偏移 | 接收缩放 |\n| --- | --- | --- |");
        foreach (var s in catalog.NativeSlots) text.AppendLine($"| {s.Key} | +{s.PlayerDataOffset} | {s.ReceiveScale.ToString(System.Globalization.CultureInfo.InvariantCulture)} |");
        text.AppendLine("\n## 效果宏目录\n");
        text.AppendLine($"C_Enchant定义 {effects.DefinitionCount} 行，完整解析失败 {effects.InvalidDefinitionCount} 行；以下宏计数保留完整原始列中的数值宏类型，失败行仍有单独诊断，不被宣称可执行。宏包括事件、控制、表现及子效果，不能当作属性种类数。\n");
        text.AppendLine("| 宏类型 | 槽位出现次数 | 有限定工厂解码器（仍检查参数） |\n| --- | --- | --- |");
        foreach (var m in effects.Macros) text.AppendLine($"| {m.Kind} | {m.Occurrences} | {m.HasQualifiedFactoryDecoder} |");
        text.AppendLine("\n## 绑定诊断\n");
        foreach (var issue in catalog.Issues) text.AppendLine($"- `{issue.Identity}`：{issue.Reason}");
        foreach (var issue in effects.Issues) text.AppendLine($"- `{issue.Identity}`：{Escape(issue.Reason)}");
        text.AppendLine("\nNative UI证据：0x1406CB270分组10/11/20/21；0x1406CD270读通用47项、武器126项、承伤30项、武器承伤63项。文本数组0x1414DE400、0x1414DE4C0、0x1414DE6C0；武器承伤更新取0x1414DE6C8[index30..92]。\n");
        text.AppendLine("所有查询通过只读ClientResourceCatalog/ClientCombatEffectCatalog，名称和效果不建立运行时JSON/CSV副本。实现、特殊显示入口和待验证范围见[工厂说明](player-attribute-factory-20261010.md)。");
        return text.ToString();
    }

    private static string Escape(string value) => value.Replace("|", "\\|", StringComparison.Ordinal)
        .Replace("\r", "", StringComparison.Ordinal).Replace("\n", "<br>", StringComparison.Ordinal);
}
