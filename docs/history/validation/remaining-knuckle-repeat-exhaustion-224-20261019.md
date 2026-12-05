# 拳刃次数耗尽224：真实接纳、拒绝与自然恢复

224正式exit0，并已独立解码原始请求、接纳／动作／CD、S8941结果、S53742 HP及Map拒绝原因。真实保留角色2973，左路0／专精60，技能52836，对被动47941／`0xC000034D`；不是Boss战。本次独立审阅未发包、未查PG、未改源、未构建或操作服务。原失败[201](remaining-knuckle-repeat-exhaustion-201-20261019.md)保持失败，没有回填。

原目录`work/logs/20261019/remaining-knuckle-repeat-exhaustion-left-224/`，起止18:09:25.368232至18:09:51.7165533+08。完整原件SHA、逐请求原始帧和十个独立门核对见`work/tmp/remaining-knuckle-repeat-exhaustion-224-independent.json`，SHA256=`50623b4bdf906ee31cbdd55cd18657745a0322ef2498acbaf0d04a833ebcd70a`。

| 实际输入 | 发送／接纳秒（首接纳为零） | 结果数／正伤总额／目标HP | 两个别名CD |
| --- | --- | --- | --- |
| 1 | −0.3963389／0 | 5／130092／−130092 | 各10t |
| 2 | 1.0990601／1.1194074 | 5／155007／−155007 | 各10t |
| 3 | 2.2004722／2.2154358 | 5／170237／−170237 | 各10t |
| 4 | 3.5761073／3.5888425 | 5／189697／−189697 | 各22t |
| 真正第5请求 | 4.6727635／无接纳 | 实际拒绝；动作0、正结果0、HP0 | 未伪造CD |
| 自然恢复后的新请求 | 5.9420367／5.9547191 | 5／193833／−193833 | 各10t |

每个正接纳均有唯一实际动作、公共Catalog配置5 cuts与本次5条原生正结果，独立解码的HP逐次一致；合计838866／−838866。配置最终cut为800ms，原Motion End1500ms仍保留作完整连续观察边界；各次实际最终结果、global gate与短CD门均确实结束后再输入，没有跳过原生门或重试凑数。第四实际full22t严格大于short10t，原strict验收门没有删除。

第5次原S40994拒绝在4.6814687秒，发送与响应均在原6秒内，且发送晚于第四最终原生cut、独立global gate和实际接纳后1秒。唯一Map原文为：

```text
Map skill admission refused: character=2973; skill=52836; phase=preflight;
operation=b6a776b6a7b24e5d8d084eaaf4e44529;
ownerEpoch=24; inputPrefix=24; reason=Cooldown.
```

这与旧008的第二次`SkillPending`分开；第5次不是技能动作仍未结束，也不是等6秒自然失效冒充耗尽。自然恢复请求在已保存完整CD deadline之后，重新接纳且回到short10t；其接纳5.9547191秒仍早于旧6秒window边界。全观察dropped0，无强制清CD／资源或虚构native Remaining字段。

正常退出原件记录`Confirmed=true`，epoch24／asset345／owner false／lease0，`Retained=true`。Map追加原件5564B，起始byte8500，SHA256=`5d998ccd15922ae0672bf50ebf337123ab18e9a570d6b5593f7665331c93cb6f`；准确Map为`work/logs/20261019/services/map/7fa6bc919bb7449b826a9e6cdb37a818/stdout.log`。

验收仅覆盖当前公共候选repeat规则的“四次接纳→可区分full→6秒内真正第5次Cooldown拒绝→完整CD自然恢复”，不是官服公式／私有计数DWORD或拳刃满层释放验收。没有native wire Remaining；计数清零仍是公共状态算法与以上实际链的有限推导。左右路全部技能、气纹双满层后的释放和后续Boss稳定性各自保留原边界。
