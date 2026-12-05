# 源神真实持久角色出战首轮 2026-10-18

`work/logs/20261018/eidolon-real-combat-001/`实际exit0、Passed=true。使用既有真实账号5526/角色2958、已拥有源神2、level80/star1，全部业务数据保留，无夹具创建/删除。实现候选见[源码记录](../implementation/character/eidolon-combat-20261018.md)，运行版本见[首批发布](../deployments/ten-profession-eidolon-20261018.md)。

S62569先恢复编队槽，C13189出生源神actor3221226288、owner2958、level80、picture610011、HP/Max131654。当前资料允许54001/54002/54003三技能，本轮实际正伤仅严格确认54001，不扩为三技能均验收。

只发送选择目标3221226287，没有玩家攻击。独立解原hex的`independent-hp-audit.json`：S8941的54001/source3221226288/target3221226287/value30156/flags257，与S53742/key0的-30156逐点相等；目标1999999999→1999969843。

收起移除准确旧actor；再次召唤与同槽替换得到3221226298→3221226302。主人死亡时旧源神退休、死亡召唤拒绝，复活后可重召。活源神3221226304在场时正常退选，原epoch14实际释放后重入epoch15，没有跨代复用旧actor或自动重召。完整检查点及原帧见`evidence-2958.json`。

最终公共同代Confirmed后`release.json`为epoch15、AssetVersion103、OwnerPresent=false、Lease0，PrimaryFailure/CleanupFailure均null。退选后原临时目标已不可见，准确killtarget清理被正常资格门拒绝并记录警告，没有绕过门或删除数据。事后`work/tmp/eidolon-real-combat-001-after-*`核对同五实例/构建Ready/auth、47依赖、四端口和Unresolved0，未重启以取得通过。

边界：GM用于受控主人死亡/复活及HP准备，属于单owner协议生命周期。尚不覆盖不同源神编队切换、全部三技能/十源神、同账号第二角色占用竞争、守护、普通攻击、连携、完整拥有库、图形客户端或两队机制Boss。level80是明确开发准备，不证明自然养成或官服公式。
