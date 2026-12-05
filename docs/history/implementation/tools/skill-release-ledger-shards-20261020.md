# 技能验收账本分片：2026-10-20

本批仅改变证据账本存储与工具读取方式。唯一入口仍为 [`docs/modules/combat-skill-release-acceptance.json`](../../../modules/combat-skill-release-acceptance.json)，未产生新的技能通过记录，未操作登录、PG、原生协议、服务或游戏构建。正式可读表、current-view和工作簿交由后续既有导出流程生成。

迁移时原Schema1为404240字节、93条历史记录，按原追加顺序折叠后83项当前通过。历史包含86条通过、2条失败、4条专项和1条待复验；同一上下文不同批次的失败、复验与证据补强都保留，未按批次编号或日期重新排序，也未用83条当前结果覆盖93条历史。

## 存储与读取契约

SchemaVersion=2的canonical仅保存原有元数据和明确分片索引，不再内嵌Records：

- `RecordCount`是全部历史记录数量。
- `RecordFileMaxBytes`是单片完整UTF8 JSON实际字节上限，默认131072，读取时拒绝超过128KiB的上限声明。
- `RecordFiles`按原追加顺序逐片列出`Path`、`Count`、`Bytes`、完整小写`Sha256`。
- 分片位于同目录的`combat-skill-release-acceptance.records/`，文件名为`records-序号六位-完整SHA256.json`；片内为`SchemaVersion=1`与`Records`数组。
- canonical本身上限512KiB，单条记录超过分片上限会明确拒绝，不拆坏记录。

`load_ledger(path)`同时严格读取Schema1与Schema2。它返回包含合并后`Records`的字典；Schema2的磁盘索引字段仍保留。业务证据资格继续由`validate_ledger(ledger, inventory)`逐记录核验，分片hash通过不能代替facts、当前资源身份、EvidenceHashes和Review原件hash。

Schema2拒绝缺失或错误版本、布尔值冒充整数、Records与RecordFiles混用、缺少显式计数、错误片数/字节/hash、JSON重复成员、缺片、重复分片及跨片同上下文同批次重复记录。路径必须完全匹配当前manifest所属的分片目录、顺序和内容hash；绝对路径、盘符、UNC、反斜杠、`..`、大小写别名及解析后目录junction/文件别名均拒绝。加载器仅读取manifest明确列出的文件，不扫描目录补片，也不把错误降为空Records。

空账本只有明确`RecordCount=0`且`RecordFiles=[]`才成立，不用缺失字段代表空。

## 写入与原子性

现有`record`先完成整批资格和原件校验，再调用公共`save_ledger(path, ledger, expected_sha256=...)`。已有记录必须保持完整前缀相等，只可追加和修改元数据。Schema1仍可按旧格式追加；格式升级必须显式执行`migrate`。

共同写入入口使用排他文件锁，持锁重载当前账本，并核对调用者加载前的manifest摘要。旧调用者不能覆盖另一writer已提交的追加；需重载后重新应用。锁异常遗留时先核其PID和操作，不自动按时间删除锁。

Schema2追加仅重分片原末片与新增记录，历史已关闭片不重写。新末片使用内容寻址文件名，先完整写入、flush并发布新片，最后在同目录原子替换manifest。即使新片完成后、索引切换前中断，旧索引仍能完整读取。被替代的旧末片作为未引用不可变文件保留，避免破坏已读取旧manifest的并发只读者；未引用片没有权威性，也不自动加入账本，本批不增加自动清理机制。

索引提交前再次检查原manifest未被工具外写入改变。任意新记录不合格、重复、单条过大或写入失败均不将前面的部分记录提交。文件层原子替换与锁属于账本工具，不代表跨文件断电持久事务或业务PG事务。

## 调用方式与消费者

原CLI不变：

```powershell
.venv/Scripts/python.exe -B scripts/dev/skill_release_acceptance.py record --inventory <冻结inventory> --review <新独审review>
.venv/Scripts/python.exe -B scripts/dev/skill_release_acceptance.py build --inventory <冻结inventory> --seed <既有seed>
```

原生登记复核`scripts/dev/verify_skill_release_registration.py`已改为公共`load_ledger`。工作簿export与工作簿验证工具读取current-view，无需识别分片；未修改这些builder或历史work/tmp快照脚本。

需要修改账本元数据时使用同一追加安全入口：

```python
from skill_release_acceptance import digest, load_ledger, save_ledger

before = digest(path)
ledger = load_ledger(path)
ledger["CurrentProfession"] = profession
save_ledger(path, ledger, expected_sha256=before)
```

不要对Schema2普通JSON读取后取不存在的`Records`，也不要把合并后的Records直接写回manifest。

本次显式迁移命令：

```powershell
.venv/Scripts/python.exe -B scripts/dev/skill_release_acceptance.py migrate --inventory work/tmp/skill-acceptance-inventory-20261020.json --backup work/tmp/combat-skill-release-acceptance-schema1-before-shards-20261020.json
```

`--backup`必须是不存在的work/tmp路径，精确保留原canonical字节，不创建数据库备份，也不将原Schema1副本放入docs。Schema2再次执行迁移会拒绝，不能借迁移重分片或覆盖现有历史。

## 本次迁移与窄验证

迁移原件SHA256为`21bcc46e52dc67b32bb9262c36cb63ab9cce4356ff989cc29f5765c85e17241d`。迁移完成时canonical为2795字节，SHA256为`0d60b1fe510aa06d355f582f99daccb957a11b03819aca503b580f289469a538`；四片记录数31、23、36、3，实际UTF8字节126848、128272、128543、11170，合计93条。此处为迁移时快照，后续合法追加会改变manifest和末片。

以全部93条真实文件证据执行了纯文件往返验证，迁移前后记录逐项、逐序、元数据、EvidenceHashes和Review完全相等，全部原证据及review原件hash重新核对，当前83项通过不变。临时目录中的诊断记录不进入canonical，不代表新的技能验收。

纯文件验证覆盖hash篡改、缺片、错计数、错误路径和版本、跨片重复、末片滚动、历史满片字节及mtime不变、旧记录改写拒绝、后置非法记录不部分提交、manifest提交前故障、未引用片忽略、写锁及过期writer拒绝、Schema1追加与超大单条拒绝。34项通过；普通symlink创建因Windows特权不足保留原未执行结果，随后通过真实目录junction另行验证解析后别名拒绝，未改写原失败记录。

独立证明保留于work/tmp：

- `skill-release-ledger-shards-file-validation-20261020.json`：纯文件窄验证及当时工具hash。
- `skill-release-ledger-shards-junction-validation-20261020.json`：真实junction拒绝补验。
- `skill-release-ledger-shards-migration-proof-20261020.json`：实际迁移、原canonical精确副本hash、四片hash/大小及93条/83通过等值证明。

未运行全量工具审计、产品编译或游戏回归。Schema2存储通过不扩大既有技能释放、效果、公式、图形表现或21职业全技能完成边界。
