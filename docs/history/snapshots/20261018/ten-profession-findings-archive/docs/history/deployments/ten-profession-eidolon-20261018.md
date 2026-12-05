# 源神与六职业公共机制首批发布 2026-10-18

范围为本批源神及六职业集中验证所需公共机制；[目标仍进行中](../../findings/ten-profession-eidolon-boss-20261018.md)。只更新五服务完整产物和依赖，无DDL、全量测试、备份或其它进程更新。

`work/tmp/ten-profession-eidolon-production-build-002.log`为必要增量构建0警告/0错误，复用restore、采用工作区TEMP。首次默认restore因系统NuGetScratch锁权限失败，001日志保留，只终止核对后的本任务build进程36596，没有删除系统锁或终止服务。

正常`services:down`实际exit0，原根完成五服务排空，Archive最后、forced=false。配置首次通过旧Windows PowerShell启动后无法加载Get-FileHash，尚未复制/启动；Task的这个入口改为本机已有pwsh7，`configure-002`成功，原失败保留。`copy-001`完整复制，`start-001`按依赖启动，均exit0，没有异常恢复、清owner或伪造回执。

| 角色 | PID | instance | 主DLL SHA256 |
| --- | --- | --- | --- |
| Archive | 44016 | d6a35c1b-022c-4ae7-8b26-69730592f0dd | f5d7f0d242a955f781ebb4a15d4a5edc34dc81f4dd78ed29ffcdcb4b9f9a55cb |
| Login | 26628 | 6dc89a53-83cf-49b8-8081-80f320988920 | d7ac603e52a4155a154e8b598aba40001a58539ff9aad1a33d4b5f7108944762 |
| Game | 30536 | e0259a5f-3135-4db2-9049-d3ff967ecc3d | 4a8f340bcbd61c50006fc3e18db76d189935f270daa717426e2fc5766607018f |
| Map | 42724 | c040d270-2621-4c9c-b663-b8cee08f2324 | abd11d47ad7956085e16e0b92389a67abce7d6084319dd0525a8d8528207c3ac |
| Gateway | 36940 | 13cb886a-9c84-4d9f-b42c-6a24e06ae14a | fbf1270cb902b51e7cf1d2862aa3846596ddd589074c60f9e668b23b9a432276 |

`work/tmp/ten-profession-eidolon-deployed-001-{fleet,dependency-hashes,ports}.json`和verify.log确认五服务认证Ready、运行主DLL及47项角色依赖与完整构建匹配、Gateway6545–6548实际监听和Unresolved0。发布结果不能替代技能、源神或Boss验收。
