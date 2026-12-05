using System.Text;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static class SkillAuditReport
{
    public static string Build(ClientSkillCatalog catalog, string gameHash, string indexHash)
    {
        var text = new StringBuilder();
        text.AppendLine("# 当前版本职业技能与学习条件");
        text.AppendLine();
        text.AppendLine("日期：2026-10-09。仅 Aura Kingdom Impact / 源神启动 18.0.1.58。");
        text.AppendLine($"客户端 SHA-256：`{gameHash}`；packageindex SHA-256：`{indexHash}`。");
        text.AppendLine();
        text.AppendLine("来源为当前规范资料库的 C_WeaponSkill、C_Spell、T_Spell_cn、T_TextIndex_cn；ID均为原始客户端ID。");
        text.AppendLine("职业名称由 .58 MCP 的 0x1405596F0 → 0x140559820 与当前中文表核对；不是 C_Class 的15行职业ID。");
        text.AppendLine("主/副武等级字段及未习得显示由 SkillMainWnd 的 0x140C94EB0 / 0x140C95C50 确认，");
        text.AppendLine("字段原序号70/71分别读入定义+604/+606。空值在客户端数值读取中为0；0不能单独解释为自动习得。");
        text.AppendLine("类型2按普通职业技能展示，类型18单列保留；同名变体、切换形态及特殊条件不会因表内等级低而自动授予。");
        text.AppendLine("这里只列技能主面板相关的职业专属类型2/18；奥义、组合、专精等其他家族仍留在资料库，尚未建立授予规则。");
        text.AppendLine("等级是学习的必要条件，完整学习事务、升阶值、前置任务/形态条件仍待验证。登记值的战斗含义不以该表推断。");
        text.AppendLine("当前下发只采用同职业官服已观察的一级初始登记，详见 [初始技能下发](player-initial-skills.md)。");
        text.AppendLine("原列33的目标模式7/8按当前解析器归一为4/5；原列40基础最大距离已由当前两actor距离消费者确认。");
        text.AppendLine("这只是模板输入；角色效果、实际服务端施法判定与普通伤害仍待接通，原列41继续保留未命名float。");
        text.AppendLine($"目标输入诊断 {catalog.TargetingIssues.Count} 项；问题仅省略该技能的typed目标输入，保留职业定义与原始资料。");
        text.AppendLine();
        text.AppendLine($"共 {catalog.Classes.Count} 个武器职业，{catalog.Classes.Sum(c => c.Skills.Count(s => s.Kind == 2))} 条类型2定义、" +
            $"{catalog.Classes.Sum(c => c.Skills.Count(s => s.Kind == 18))} 条类型18定义（含内部变体）。");
        text.AppendLine();
        text.AppendLine("## 一级普通技能候选总览");
        text.AppendLine();
        text.AppendLine("候选仅表示主武等级要求为1；不是每个职业已确认的官服初始登记列表。");
        text.AppendLine();
        text.AppendLine("| 职业 | 职业掩码 | 主武1级候选（含形态/变体） |");
        text.AppendLine("| --- | ---: | --- |");
        foreach (var profession in catalog.Classes)
            text.AppendLine($"| {Escape(profession.Name)} | {profession.ClassMask} | " +
                string.Join("；", profession.Skills.Where(s => s.Kind == 2 && s.MainRequiredLevel == 1)
                    .Select(s => $"{Escape(s.Name)}({s.SkillId})")) + " |");
        foreach (var profession in catalog.Classes)
        {
            text.AppendLine();
            text.AppendLine($"## {profession.Name}（掩码 {profession.ClassMask}）");
            foreach (var kind in new uint[] { 2, 18 })
            {
                var skills = profession.Skills.Where(s => s.Kind == kind).ToArray();
                if (skills.Length == 0) continue;
                text.AppendLine();
                text.AppendLine(kind == 2 ? "### 普通技能定义（类型2，含变体）" : "### 其他类型18定义（授予条件待验证）");
                text.AppendLine();
                text.AppendLine("| 客户端ID | 名称 | 主武等级 | 副武等级 | 原值列72（待验） | 精通值列73 | 标志列31 | 目标模式（归一） | 基础最大距离（列40） | 形状尺寸（列41，依模式解释） |");
                text.AppendLine("| ---: | --- | ---: | ---: | ---: | ---: | --- | ---: | ---: | ---: |");
                foreach (var skill in skills)
                    text.AppendLine($"| {skill.SkillId} | {Escape(skill.Name)} | {skill.MainRequiredLevel} | {skill.SubRequiredLevel} | " +
                        $"{skill.Field72} | {skill.MasteryValue} | 0x{skill.Flags:X} | " +
                        $"{skill.Targeting?.TargetMode.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "待验证"} | " +
                        $"{skill.Targeting?.BaseMaximumRange.ToString("G9", System.Globalization.CultureInfo.InvariantCulture) ?? "待验证"} | " +
                        $"{skill.Targeting?.AreaShapeExtent.ToString("G9", System.Globalization.CultureInfo.InvariantCulture) ?? "待验证"} |");
            }
        }
        text.AppendLine();
        text.AppendLine("此文档是资料库分析结果，不是服务端定义来源。可用 `task client:skills:audit` 从同一资料库重新生成；服务端始终直接读取 SQLite。");
        return text.ToString();
    }

    private static string Escape(string text) => text.Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");
}
