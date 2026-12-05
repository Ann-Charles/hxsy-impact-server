# 剩余职业公共修复节点220（2026-10-19）

## 范围及依据

本节点承接190，修改8个公共产品文件。手里剑右专精51000经公共`equipment-event`入口执行次数护盾后续52748时，原固定发射体限定category6和AI零速度，拒绝当前39965替身。51000来源为当前`C_WeaponExpert`原client_id28的右路第三成长串，不是饰品授予。

改为按完整当前模型、等级、HP、body、有限寿命、无动作/阶段技能AI及可闭合的非攻击出生效果图资格接入。保留模板原速度，不安装移动或攻击AI；只增加图内有界敌向嘲讽、自身祖先根清理、自身−100%MaxHP终态及对应自身选择器。1124全零槽映射既有实例化嘲讽是显式本地候选，P1=1等未知参数继续拒绝；不宣称官服算法，不将未知字段升级为已确认。

另在既有角色移动流程的两处取消入口补充准备/持续技能被原生移动打断的具体原因。条件、顺序、计时和取消行为未变。C204原始`unclassified`记录保留；该改动不把其旧结果改写为新原因。

## 必要检查和运行切换

- 8个修改文件的`server:reuse:check --database`通过，定向空白检查通过。
- 必要增量构建一次，31.43秒，0警告、0错误；冻结187个产品源、196个完整构建文件。
- 公共管理器先核对原五服务真实运行身份和健康，再执行开发态直接停止。准确退出、租约释放及`crash-retired`记录以原日志为准，未表述为`SafelyStopped`。
- 刷新构建pin、复制完整196个构建及依赖、启动五服务；全部196个运行文件hash、47项依赖、四个外部端口和五服务认证健康核对通过。

Core SHA-256：`48F056BBD140E2B9616ADB67880E3CBB54127CE4EDD17361BF06EC4BAAE7D1E2`。

| 服务 | 启动PID |
| --- | --- |
| Archive | 2876 |
| Login | 1288 |
| Game | 16796 |
| Map | 2820 |
| Gateway | 20208 |

## 原始证据与验收边界

忽略目录保留`work/tmp/remaining-professions-production220-{source-files,fixed-artifacts,build-proof}.json`、`remaining-public-mechanisms-{selected,reuse,diff}-220.*`、`remaining-professions-before-development-stop-220.json`、`remaining-professions-development-stop-220.log`和`remaining-professions-published-220-*`。源冻结另见`remaining-decoy-fixed-emitter-D205-D209-source-stable.json`与`remaining-zero-cancel-204-source-freeze.json`。

本记录确认源码、必要编译及这次运行切换。真实替身出生、减伤、仇恨目标、消失回血和寿命效果待新批保留账号验证；源神精确同点直线几何及原生移动取消亦须独立新批验证。原D205/206/209提交失败、D209死亡、189同点失败、201连击次数未证实均原样保留。未执行全量检查、全量回归、数据库迁移或数据清理。
