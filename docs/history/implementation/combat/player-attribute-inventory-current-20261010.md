# 当前 Impact 属性目录（工具生成）

版本：18.0.1.58；模块：game.bin；基址：0x140000000。

游戏 SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。

资源索引 SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。

中文名称来源：`T_TextIndex_cn.ini`，表 SHA-256 `7e41c82b67312bb3c1323c51c3745748c961cdba2f8f6d32ed43b514978dfef6`，资源键 `3e734f53c73bf4c7`。

本轮登记 298 个自身属性浮点缓存槽位、266 个面板逻辑项、14 个已存在消费者的基础/核心通道、27 个语义待映射的浮点通道，共 307 个逻辑定义。槽位、显示项、业务通道不等同于已接通的战斗属性数量。

NativeKey 只是缓存入口；显示值可能由多个字段计算，不能直接充当最终战斗值。面板通道的单位、宏映射、叠加规则、取整和公式尚未全面确认，ConsumerQualified=false。

## 逻辑定义

| 定义 ID | 当前客户端名称 | 文本 ID | 缓存键 | 阶段分类 | 单位 | 条件 | 条件已映射 | 已有消费者资格 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| panel.10.0 | 主武器的伤害提高 | 5661 | 1072 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":"main","AttackerCategory":null} | True | False |
| panel.10.1 | 主武器的爆击率提高 | 5662 | 1073 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":"main","AttackerCategory":null} | True | False |
| panel.10.2 | 主武器的爆击伤害提高 | 5663 | 1074 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":"main","AttackerCategory":null} | True | False |
| panel.10.3 | 副武器的伤害增加 | 5664 | 1075 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":"secondary","AttackerCategory":null} | True | False |
| panel.10.4 | 副武器的爆击率 | 5665 | 1076 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":"secondary","AttackerCategory":null} | True | False |
| panel.10.5 | 副武器的爆击伤害 | 5666 | 1077 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":"secondary","AttackerCategory":null} | True | False |
| panel.10.6 | 对所有目标的伤害 | 4435 | 1078 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.7 | 对所有目标的爆击率 | 4436 | 1079 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.8 | 对所有目标的爆击伤害 | 4437 | 1080 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.9 | 对所有目标的穿透伤害提高 | 11532 | 1081 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.10 | 对头目怪物的伤害 | 5667 | 1082 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":"boss","WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.11 | 对头目怪物的爆击率 | 5668 | 1083 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":"boss","WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.12 | 对头目怪物的爆击伤害 | 5669 | 1084 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":"boss","WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.13 | 对头目怪物的穿透伤害提高 | 11533 | 1085 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":"boss","WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.14 | 对精英怪物的伤害 | 5670 | 1086 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":"elite","WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.15 | 对精英怪物的爆击率 | 5671 | 1087 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":"elite","WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.16 | 对精英怪物的爆击伤害 | 5672 | 1088 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":"elite","WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.17 | 对精英怪物的穿透伤害提高 | 11534 | 1089 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":"elite","WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.18 | 对敌对玩家的伤害 | 5673 | 1090 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":"hostile-player","WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.19 | 对敌对玩家的爆击率 | 5674 | 1091 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":"hostile-player","WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.20 | 对敌对玩家的爆击伤害 | 5675 | 1092 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":"hostile-player","WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.21 | 对敌对玩家的穿透伤害提高 | 11535 | 1093 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":"hostile-player","WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.22 | 对物理属性的伤害 | 4461 | 1094 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":0,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.23 | 对暴风属性的伤害 | 5676 | 1095 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":1,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.24 | 对火焰属性的伤害 | 5677 | 1096 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":2,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.25 | 对雷电属性的伤害 | 5678 | 1097 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":3,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.26 | 对冰雪属性的伤害 | 5679 | 1098 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":4,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.27 | 对圣光属性的伤害 | 5680 | 1099 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":5,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.28 | 对黑暗属性的伤害 | 5681 | 1100 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":6,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.29 | 物理属性技能伤害 | 9599 | 1101 | OutgoingDamage | Unknown | {"SkillElement":0,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.30 | 暴风属性技能伤害 | 9600 | 1102 | OutgoingDamage | Unknown | {"SkillElement":1,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.31 | 火焰属性技能伤害 | 9601 | 1103 | OutgoingDamage | Unknown | {"SkillElement":2,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.32 | 雷电属性技能伤害 | 9602 | 1104 | OutgoingDamage | Unknown | {"SkillElement":3,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.33 | 冰雪属性技能伤害 | 9603 | 1105 | OutgoingDamage | Unknown | {"SkillElement":4,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.34 | 圣光属性技能伤害 | 9604 | 1106 | OutgoingDamage | Unknown | {"SkillElement":5,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.35 | 黑暗属性技能伤害 | 9605 | 1107 | OutgoingDamage | Unknown | {"SkillElement":6,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.36 | 日轮技能伤害 | 11918 | 1108 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| panel.10.37 | 月华技能伤害 | 11919 | 1109 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| panel.10.38 | 星耀技能伤害 | 11920 | 1110 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| panel.10.39 | 对韧性怪物的穿透效果 | 6503 | 1111 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| panel.10.40 | 穿透 | 11529 | 1112 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.41 | 穿透伤害 | 11530 | 1113 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.42 | 破军值 | 9380 | 1114 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.43 | 破军提高 | 9381 | 1115 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.44 | 造成伤害上限提高 | 4438 | 1116 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.45 | 爆击伤害上限提高 | 4439 | 1117 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.10.46 | 恶人值 | 4213 |  | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.0 | 双刀的伤害 | 10403 | 1118 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":7,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.1 | 双刀的爆击机率 | 10404 | 1119 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":7,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.2 | 双刀的爆击伤害 | 10405 | 1120 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":7,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.3 | 剑盾的伤害 | 10406 | 1121 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":8,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.4 | 剑盾的爆击机率 | 10407 | 1122 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":8,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.5 | 剑盾的爆击伤害 | 10408 | 1123 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":8,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.6 | 双手斧的伤害 | 10409 | 1124 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":9,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.7 | 双手斧的爆击机率 | 10410 | 1125 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":9,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.8 | 双手斧的爆击伤害 | 10411 | 1126 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":9,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.9 | 双手杖的伤害 | 10412 | 1127 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":10,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.10 | 双手杖的爆击机率 | 10413 | 1128 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":10,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.11 | 双手杖的爆击伤害 | 10414 | 1129 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":10,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.12 | 双枪的伤害 | 10415 | 1130 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":11,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.13 | 双枪的爆击机率 | 10416 | 1131 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":11,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.14 | 双枪的爆击伤害 | 10417 | 1132 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":11,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.15 | 火炮的伤害 | 10418 | 1133 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":12,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.16 | 火炮的爆击机率 | 10419 | 1134 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":12,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.17 | 火炮的爆击伤害 | 10420 | 1135 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":12,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.18 | 法书的伤害 | 10421 | 1136 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":13,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.19 | 法书的爆击机率 | 10422 | 1137 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":13,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.20 | 法书的爆击伤害 | 10423 | 1138 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":13,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.21 | 小竖琴的伤害 | 10424 | 1139 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":14,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.22 | 小竖琴的爆击机率 | 10425 | 1140 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":14,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.23 | 小竖琴的爆击伤害 | 10426 | 1141 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":14,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.24 | 拳刃的伤害 | 10427 | 1142 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":15,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.25 | 拳刃的爆击机率 | 10428 | 1143 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":15,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.26 | 拳刃的爆击伤害 | 10429 | 1144 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":15,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.27 | 战弓的伤害 | 10430 | 1145 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":16,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.28 | 战弓的爆击机率 | 10431 | 1146 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":16,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.29 | 战弓的爆击伤害 | 10432 | 1147 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":16,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.30 | 太刀的伤害 | 10433 | 1148 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":17,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.31 | 太刀的爆击机率 | 10434 | 1149 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":17,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.32 | 太刀的爆击伤害 | 10435 | 1150 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":17,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.33 | 镰刀的伤害 | 10436 | 1151 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":18,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.34 | 镰刀的爆击机率 | 10437 | 1152 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":18,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.35 | 镰刀的爆击伤害 | 10438 | 1153 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":18,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.36 | 圣剑的伤害 | 10439 | 1154 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":19,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.37 | 圣剑的爆击机率 | 10440 | 1155 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":19,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.38 | 圣剑的爆击伤害 | 10441 | 1156 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":19,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.39 | 手里剑的伤害 | 10442 | 1157 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":20,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.40 | 手里剑的爆击机率 | 10443 | 1158 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":20,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.41 | 手里剑的爆击伤害 | 10444 | 1159 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":20,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.42 | 魔枪的伤害 | 10445 | 1160 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":21,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.43 | 魔枪的爆击机率 | 10446 | 1161 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":21,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.44 | 魔枪的爆击伤害 | 10447 | 1162 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":21,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.45 | 撼魂弦的伤害 | 10448 | 1163 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":22,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.46 | 撼魂弦的爆击机率 | 10449 | 1164 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":22,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.47 | 撼魂弦的爆击伤害 | 10450 | 1165 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":22,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.48 | 幻龙偶的伤害 | 10451 | 1166 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":23,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.49 | 幻龙偶的爆击机率 | 10452 | 1167 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":23,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.50 | 幻龙偶的爆击伤害 | 10453 | 1168 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":23,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.51 | 御神鞭的伤害 | 10454 | 1169 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":24,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.52 | 御神鞭的爆击机率 | 10455 | 1170 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":24,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.53 | 御神鞭的爆击伤害 | 10456 | 1171 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":24,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.54 | 升龙棍的伤害 | 10457 | 1172 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":25,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.55 | 升龙棍的爆击机率 | 10458 | 1173 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":25,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.56 | 升龙棍的爆击伤害 | 10459 | 1174 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":25,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.57 | 星天球的伤害 | 10460 | 1175 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":26,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.58 | 星天球的爆击机率 | 10461 | 1176 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":26,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.59 | 星天球的爆击伤害 | 10462 | 1177 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":26,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.60 | 源核炮的伤害 | 10463 | 1178 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":27,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.61 | 源核炮的爆击机率 | 10464 | 1179 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":27,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.62 | 源核炮的爆击伤害 | 10465 | 1180 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":27,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.63 | 对双刀的伤害 | 10466 | 1181 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":7,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.64 | 对双刀的爆击机率 | 10467 | 1182 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":7,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.65 | 对双刀的爆击伤害 | 10468 | 1183 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":7,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.66 | 对剑盾的伤害 | 10469 | 1184 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":8,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.67 | 对剑盾的爆击机率 | 10470 | 1185 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":8,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.68 | 对剑盾的爆击伤害 | 10471 | 1186 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":8,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.69 | 对双手斧的伤害 | 10472 | 1187 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":9,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.70 | 对双手斧的爆击机率 | 10473 | 1188 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":9,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.71 | 对双手斧的爆击伤害 | 10474 | 1189 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":9,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.72 | 对双手杖的伤害 | 10475 | 1190 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":10,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.73 | 对双手杖的爆击机率 | 10476 | 1191 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":10,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.74 | 对双手杖的爆击伤害 | 10477 | 1192 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":10,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.75 | 对双枪的伤害 | 10478 | 1193 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":11,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.76 | 对双枪的爆击机率 | 10479 | 1194 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":11,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.77 | 对双枪的爆击伤害 | 10480 | 1195 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":11,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.78 | 对火炮的伤害 | 10481 | 1196 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":12,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.79 | 对火炮的爆击机率 | 10482 | 1197 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":12,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.80 | 对火炮的爆击伤害 | 10483 | 1198 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":12,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.81 | 对法书的伤害 | 10484 | 1199 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":13,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.82 | 对法书的爆击机率 | 10485 | 1200 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":13,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.83 | 对法书的爆击伤害 | 10486 | 1201 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":13,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.84 | 对小竖琴的伤害 | 10487 | 1202 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":14,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.85 | 对小竖琴的爆击机率 | 10488 | 1203 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":14,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.86 | 对小竖琴的爆击伤害 | 10489 | 1204 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":14,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.87 | 对拳刃的伤害 | 10490 | 1205 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":15,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.88 | 对拳刃的爆击机率 | 10491 | 1206 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":15,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.89 | 对拳刃的爆击伤害 | 10492 | 1207 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":15,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.90 | 对战弓的伤害 | 10493 | 1208 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":16,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.91 | 对战弓的爆击机率 | 10494 | 1209 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":16,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.92 | 对战弓的爆击伤害 | 10495 | 1210 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":16,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.93 | 对太刀的伤害 | 10496 | 1211 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":17,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.94 | 对太刀的爆击机率 | 10497 | 1212 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":17,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.95 | 对太刀的爆击伤害 | 10498 | 1213 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":17,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.96 | 对镰刀的伤害 | 10499 | 1214 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":18,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.97 | 对镰刀的爆击机率 | 10500 | 1215 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":18,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.98 | 对镰刀的爆击伤害 | 10501 | 1216 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":18,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.99 | 对圣剑的伤害 | 10502 | 1217 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":19,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.100 | 对圣剑的爆击机率 | 10503 | 1218 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":19,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.101 | 对圣剑的爆击伤害 | 10504 | 1219 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":19,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.102 | 对手里剑的伤害 | 10505 | 1220 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":20,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.103 | 对手里剑的爆击机率 | 10506 | 1221 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":20,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.104 | 对手里剑的爆击伤害 | 10507 | 1222 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":20,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.105 | 对魔枪的伤害 | 10508 | 1223 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":21,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.106 | 对魔枪的爆击机率 | 10509 | 1224 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":21,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.107 | 对魔枪的爆击伤害 | 10510 | 1225 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":21,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.108 | 对撼魂弦的伤害 | 10511 | 1226 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":22,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.109 | 对撼魂弦的爆击机率 | 10512 | 1227 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":22,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.110 | 对撼魂弦的爆击伤害 | 10513 | 1228 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":22,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.111 | 对幻龙偶的伤害 | 10514 | 1229 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":23,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.112 | 对幻龙偶的爆击机率 | 10515 | 1230 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":23,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.113 | 对幻龙偶的爆击伤害 | 10516 | 1231 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":23,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.114 | 对御神鞭的伤害 | 10517 | 1232 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":24,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.115 | 对御神鞭的爆击机率 | 10518 | 1233 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":24,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.116 | 对御神鞭的爆击伤害 | 10519 | 1234 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":24,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.117 | 对升龙棍的伤害 | 10520 | 1235 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":25,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.118 | 对升龙棍的爆击机率 | 10521 | 1236 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":25,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.119 | 对升龙棍的爆击伤害 | 10522 | 1237 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":25,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.120 | 对星天球的伤害 | 10523 | 1238 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":26,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.121 | 对星天球的爆击机率 | 10524 | 1239 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":26,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.122 | 对星天球的爆击伤害 | 10525 | 1240 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":26,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.123 | 对源核炮的伤害 | 10526 | 1241 | OutgoingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":27,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.124 | 对源核炮的爆击机率 | 10527 | 1242 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":27,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.11.125 | 对源核炮的爆击伤害 | 10528 | 1243 | Critical | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":27,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.20.0 | 受到所有伤害降低 | 2409 | 1244 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.20.1 | 受到所有爆击率降低 | 2410 | 1245 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.20.2 | 受到所有爆击伤害降低 | 2411 | 1246 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.20.3 | 受到头目怪物的伤害额外降低 | 5682 | 1247 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":"boss"} | True | False |
| panel.20.4 | 受到头目怪物的爆击率额外降低 | 5683 | 1248 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":"boss"} | True | False |
| panel.20.5 | 受到头目怪物的爆击伤害额外降低 | 5684 | 1249 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":"boss"} | True | False |
| panel.20.6 | 受到精英怪物的伤害额外降低 | 5685 | 1250 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":"elite"} | True | False |
| panel.20.7 | 受到精英怪物的爆击率额外降低 | 5686 | 1251 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":"elite"} | True | False |
| panel.20.8 | 受到精英怪物的爆击伤害额外降低 | 5687 | 1252 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":"elite"} | True | False |
| panel.20.9 | 受到敌对玩家的伤害额外降低 | 5688 | 1253 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":"hostile-player"} | True | False |
| panel.20.10 | 受到敌对玩家的爆击率额外降低 | 5689 | 1254 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":"hostile-player"} | True | False |
| panel.20.11 | 受到敌对玩家的爆击伤害额外降低 | 5690 | 1255 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":"hostile-player"} | True | False |
| panel.20.12 | 治疗值提高 | 5691 | 1256 | Healing | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.20.13 | 被治疗值提高 | 5692 | 1257 | Healing | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.20.14 | 每次攻击的吸血百分比 | 5693 | 1258 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.20.15 | 反弹受到的伤害百分比 | 5694 | 1259 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.20.16 | 杀怪经验值提高 | 5695 | 1260 | Reward | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.20.17 | 掉宝率提高 | 5696 | 1261 | Reward | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.20.18 | 受到物理属性的伤害 | 9461 | 1262 | IncomingDamage | Unknown | {"SkillElement":0,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.20.19 | 受到暴风属性的伤害 | 9208 | 1263 | IncomingDamage | Unknown | {"SkillElement":1,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.20.20 | 受到火焰属性的伤害 | 9209 | 1264 | IncomingDamage | Unknown | {"SkillElement":2,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.20.21 | 受到雷电属性的伤害 | 9210 | 1265 | IncomingDamage | Unknown | {"SkillElement":3,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.20.22 | 受到冰雪属性的伤害 | 9211 | 1266 | IncomingDamage | Unknown | {"SkillElement":4,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.20.23 | 受到圣光属性的伤害 | 9212 | 1267 | IncomingDamage | Unknown | {"SkillElement":5,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.20.24 | 受到黑暗属性的伤害 | 9213 | 1268 | IncomingDamage | Unknown | {"SkillElement":6,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.20.25 | 受到日轮技能伤害 | 11921 | 1269 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| panel.20.26 | 受到月华技能伤害 | 11922 | 1270 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| panel.20.27 | 受到星耀技能伤害 | 11923 | 1271 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| panel.20.28 | 受到额外连击的伤害 | 4441 | 1272 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| panel.20.29 | 韧性(仅PVP有效) | 11537 | 1273 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| panel.21.0 | 受到双刀的伤害额外 | 10531 | 1274 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":7,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.1 | 受到双刀的爆击机率额外 | 10532 | 1275 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":7,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.2 | 受到双刀的爆击伤害额外 | 10533 | 1276 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":7,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.3 | 受到剑盾的伤害额外 | 10534 | 1277 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":8,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.4 | 受到剑盾的爆击机率额外 | 10535 | 1278 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":8,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.5 | 受到剑盾的爆击伤害额外 | 10536 | 1279 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":8,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.6 | 受到双手斧的伤害额外 | 10537 | 1280 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":9,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.7 | 受到双手斧的爆击机率额外 | 10538 | 1281 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":9,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.8 | 受到双手斧的爆击伤害额外 | 10539 | 1282 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":9,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.9 | 受到双手杖的伤害额外 | 10540 | 1283 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":10,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.10 | 受到双手杖的爆击机率额外 | 10541 | 1284 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":10,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.11 | 受到双手杖的爆击伤害额外 | 10542 | 1285 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":10,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.12 | 受到双枪的伤害额外 | 10543 | 1286 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":11,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.13 | 受到双枪的爆击机率额外 | 10544 | 1287 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":11,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.14 | 受到双枪的爆击伤害额外 | 10545 | 1288 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":11,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.15 | 受到火炮的伤害额外 | 10546 | 1289 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":12,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.16 | 受到火炮的爆击机率额外 | 10547 | 1290 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":12,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.17 | 受到火炮的爆击伤害额外 | 10548 | 1291 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":12,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.18 | 受到法书的伤害额外 | 10549 | 1292 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":13,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.19 | 受到法书的爆击机率额外 | 10550 | 1293 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":13,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.20 | 受到法书的爆击伤害额外 | 10551 | 1294 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":13,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.21 | 受到小竖琴的伤害额外 | 10552 | 1295 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":14,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.22 | 受到小竖琴的爆击机率额外 | 10553 | 1296 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":14,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.23 | 受到小竖琴的爆击伤害额外 | 10554 | 1297 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":14,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.24 | 受到拳刃的伤害额外 | 10555 | 1298 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":15,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.25 | 受到拳刃的爆击机率额外 | 10556 | 1299 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":15,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.26 | 受到拳刃的爆击伤害额外 | 10557 | 1300 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":15,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.27 | 受到战弓的伤害额外 | 10558 | 1301 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":16,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.28 | 受到战弓的爆击机率额外 | 10559 | 1302 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":16,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.29 | 受到战弓的爆击伤害额外 | 10560 | 1303 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":16,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.30 | 受到太刀的伤害额外 | 10561 | 1304 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":17,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.31 | 受到太刀的爆击机率额外 | 10562 | 1305 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":17,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.32 | 受到太刀的爆击伤害额外 | 10563 | 1306 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":17,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.33 | 受到镰刀的伤害额外 | 10564 | 1307 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":18,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.34 | 受到镰刀的爆击机率额外 | 10565 | 1308 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":18,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.35 | 受到镰刀的爆击伤害额外 | 10566 | 1309 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":18,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.36 | 受到圣剑的伤害额外 | 10567 | 1310 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":19,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.37 | 受到圣剑的爆击机率额外 | 10568 | 1311 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":19,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.38 | 受到圣剑的爆击伤害额外 | 10569 | 1312 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":19,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.39 | 受到手里剑的伤害额外 | 10570 | 1313 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":20,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.40 | 受到手里剑的爆击机率额外 | 10571 | 1314 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":20,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.41 | 受到手里剑的爆击伤害额外 | 10572 | 1315 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":20,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.42 | 受到魔枪的伤害额外 | 10573 | 1316 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":21,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.43 | 受到魔枪的爆击机率额外 | 10574 | 1317 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":21,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.44 | 受到魔枪的爆击伤害额外 | 10575 | 1318 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":21,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.45 | 受到撼魂弦的伤害额外 | 10576 | 1319 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":22,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.46 | 受到撼魂弦的爆击机率额外 | 10577 | 1320 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":22,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.47 | 受到撼魂弦的爆击伤害额外 | 10578 | 1321 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":22,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.48 | 受到幻龙偶的伤害额外 | 10579 | 1322 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":23,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.49 | 受到幻龙偶的爆击机率额外 | 10580 | 1323 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":23,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.50 | 受到幻龙偶的爆击伤害额外 | 10581 | 1324 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":23,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.51 | 受到御神鞭的伤害额外 | 10582 | 1325 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":24,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.52 | 受到御神鞭的爆击机率额外 | 10583 | 1326 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":24,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.53 | 受到御神鞭的爆击伤害额外 | 10584 | 1327 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":24,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.54 | 受到升龙棍的伤害额外 | 10585 | 1328 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":25,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.55 | 受到升龙棍的爆击机率额外 | 10586 | 1329 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":25,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.56 | 受到升龙棍的爆击伤害额外 | 10587 | 1330 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":25,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.57 | 受到星天球的伤害额外 | 10588 | 1331 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":26,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.58 | 受到星天球的爆击机率额外 | 10589 | 1332 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":26,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.59 | 受到星天球的爆击伤害额外 | 10590 | 1333 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":26,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.60 | 受到源核炮的伤害额外 | 10591 | 1334 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":27,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.61 | 受到源核炮的爆击机率额外 | 10592 | 1335 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":27,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| panel.21.62 | 受到源核炮的爆击伤害额外 | 10593 | 1336 | IncomingDamage | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":27,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | False |
| basic.rate.attack | 名称不适用或缺失；见诊断 |  | 1337 | BasePercentage | PercentagePoints | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | True |
| basic.rate.critical | 名称不适用或缺失；见诊断 |  | 1338 | BasePercentage | PercentagePoints | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | True |
| basic.rate.speed | 名称不适用或缺失；见诊断 |  | 1339 | BasePercentage | PercentagePoints | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | True |
| basic.rate.hp | 名称不适用或缺失；见诊断 |  | 1340 | BasePercentage | PercentagePoints | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | True |
| basic.rate.defence | 名称不适用或缺失；见诊断 |  | 1341 | BasePercentage | PercentagePoints | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | True |
| basic.rate.dodge | 名称不适用或缺失；见诊断 |  | 1342 | BasePercentage | PercentagePoints | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | True |
| basic.flat.attack | 名称不适用或缺失；见诊断 |  |  | BaseFlat | Flat | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | True |
| basic.flat.critical | 名称不适用或缺失；见诊断 |  |  | BaseFlat | Flat | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | True |
| basic.flat.speed | 名称不适用或缺失；见诊断 |  |  | BaseFlat | Flat | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | True |
| basic.flat.hp | 名称不适用或缺失；见诊断 |  |  | BaseFlat | Flat | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | True |
| basic.flat.defence | 名称不适用或缺失；见诊断 |  |  | BaseFlat | Flat | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | True |
| basic.flat.dodge | 名称不适用或缺失；见诊断 |  |  | BaseFlat | Flat | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | True |
| core.critical-damage | 名称不适用或缺失；见诊断 |  |  | Critical | PercentagePoints | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | True |
| core.hit | 名称不适用或缺失；见诊断 |  |  | Hit | PercentagePoints | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | True | True |
| native.float.1059 | 名称不适用或缺失；见诊断 |  | 1059 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| native.float.1060 | 名称不适用或缺失；见诊断 |  | 1060 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| native.float.1061 | 名称不适用或缺失；见诊断 |  | 1061 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| native.float.1062 | 名称不适用或缺失；见诊断 |  | 1062 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| native.float.1063 | 名称不适用或缺失；见诊断 |  | 1063 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| native.float.1064 | 名称不适用或缺失；见诊断 |  | 1064 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| native.float.1065 | 名称不适用或缺失；见诊断 |  | 1065 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| native.float.1066 | 名称不适用或缺失；见诊断 |  | 1066 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| native.float.1067 | 名称不适用或缺失；见诊断 |  | 1067 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| native.float.1068 | 名称不适用或缺失；见诊断 |  | 1068 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| native.float.1069 | 名称不适用或缺失；见诊断 |  | 1069 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| native.float.1070 | 名称不适用或缺失；见诊断 |  | 1070 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| native.float.1071 | 名称不适用或缺失；见诊断 |  | 1071 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| native.float.1343 | 名称不适用或缺失；见诊断 |  | 1343 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| native.float.1344 | 名称不适用或缺失；见诊断 |  | 1344 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| native.float.1345 | 名称不适用或缺失；见诊断 |  | 1345 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| native.float.1346 | 名称不适用或缺失；见诊断 |  | 1346 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| native.float.1347 | 名称不适用或缺失；见诊断 |  | 1347 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| native.float.1348 | 名称不适用或缺失；见诊断 |  | 1348 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| native.float.1349 | 名称不适用或缺失；见诊断 |  | 1349 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| native.float.1350 | 名称不适用或缺失；见诊断 |  | 1350 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| native.float.1351 | 名称不适用或缺失；见诊断 |  | 1351 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| native.float.1352 | 名称不适用或缺失；见诊断 |  | 1352 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| native.float.1353 | 名称不适用或缺失；见诊断 |  | 1353 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| native.float.1354 | 名称不适用或缺失；见诊断 |  | 1354 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| native.float.1355 | 名称不适用或缺失；见诊断 |  | 1355 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |
| native.float.1356 | 名称不适用或缺失；见诊断 |  | 1356 | Pending | Unknown | {"SkillElement":null,"TargetAttribute":null,"WeaponType":null,"TargetWeaponType":null,"TargetCategory":null,"WeaponSlot":null,"AttackerCategory":null} | False | False |

## 缓存入口

证据：S57191 桥接0x140415A50；自身actor ID匹配后写PlayerData。此处只收录1059..1356属性浮点区域，不把低编号角色状态控制键计为属性。1115到缓存另乘0.01；显示格式换算另行处理。

| S57191键 | PlayerData偏移 | 接收缩放 |
| --- | --- | --- |
| 1059 | +1572 | 1 |
| 1060 | +1576 | 1 |
| 1061 | +1580 | 1 |
| 1062 | +1584 | 1 |
| 1063 | +1588 | 1 |
| 1064 | +1592 | 1 |
| 1065 | +1596 | 1 |
| 1066 | +1600 | 1 |
| 1067 | +1604 | 1 |
| 1068 | +1608 | 1 |
| 1069 | +1612 | 1 |
| 1070 | +1616 | 1 |
| 1071 | +1620 | 1 |
| 1072 | +512 | 1 |
| 1073 | +516 | 1 |
| 1074 | +520 | 1 |
| 1075 | +524 | 1 |
| 1076 | +528 | 1 |
| 1077 | +532 | 1 |
| 1078 | +536 | 1 |
| 1079 | +540 | 1 |
| 1080 | +544 | 1 |
| 1081 | +548 | 1 |
| 1082 | +552 | 1 |
| 1083 | +556 | 1 |
| 1084 | +560 | 1 |
| 1085 | +564 | 1 |
| 1086 | +568 | 1 |
| 1087 | +572 | 1 |
| 1088 | +576 | 1 |
| 1089 | +580 | 1 |
| 1090 | +584 | 1 |
| 1091 | +588 | 1 |
| 1092 | +592 | 1 |
| 1093 | +596 | 1 |
| 1094 | +600 | 1 |
| 1095 | +604 | 1 |
| 1096 | +608 | 1 |
| 1097 | +612 | 1 |
| 1098 | +616 | 1 |
| 1099 | +620 | 1 |
| 1100 | +624 | 1 |
| 1101 | +628 | 1 |
| 1102 | +632 | 1 |
| 1103 | +636 | 1 |
| 1104 | +640 | 1 |
| 1105 | +644 | 1 |
| 1106 | +648 | 1 |
| 1107 | +652 | 1 |
| 1108 | +656 | 1 |
| 1109 | +660 | 1 |
| 1110 | +664 | 1 |
| 1111 | +668 | 1 |
| 1112 | +672 | 1 |
| 1113 | +676 | 1 |
| 1114 | +680 | 1 |
| 1115 | +684 | 0.01 |
| 1116 | +688 | 1 |
| 1117 | +692 | 1 |
| 1118 | +696 | 1 |
| 1119 | +700 | 1 |
| 1120 | +704 | 1 |
| 1121 | +708 | 1 |
| 1122 | +712 | 1 |
| 1123 | +716 | 1 |
| 1124 | +720 | 1 |
| 1125 | +724 | 1 |
| 1126 | +728 | 1 |
| 1127 | +732 | 1 |
| 1128 | +736 | 1 |
| 1129 | +740 | 1 |
| 1130 | +744 | 1 |
| 1131 | +748 | 1 |
| 1132 | +752 | 1 |
| 1133 | +756 | 1 |
| 1134 | +760 | 1 |
| 1135 | +764 | 1 |
| 1136 | +768 | 1 |
| 1137 | +772 | 1 |
| 1138 | +776 | 1 |
| 1139 | +780 | 1 |
| 1140 | +784 | 1 |
| 1141 | +788 | 1 |
| 1142 | +792 | 1 |
| 1143 | +796 | 1 |
| 1144 | +800 | 1 |
| 1145 | +804 | 1 |
| 1146 | +808 | 1 |
| 1147 | +812 | 1 |
| 1148 | +816 | 1 |
| 1149 | +820 | 1 |
| 1150 | +824 | 1 |
| 1151 | +828 | 1 |
| 1152 | +832 | 1 |
| 1153 | +836 | 1 |
| 1154 | +840 | 1 |
| 1155 | +844 | 1 |
| 1156 | +848 | 1 |
| 1157 | +852 | 1 |
| 1158 | +856 | 1 |
| 1159 | +860 | 1 |
| 1160 | +864 | 1 |
| 1161 | +868 | 1 |
| 1162 | +872 | 1 |
| 1163 | +876 | 1 |
| 1164 | +880 | 1 |
| 1165 | +884 | 1 |
| 1166 | +888 | 1 |
| 1167 | +892 | 1 |
| 1168 | +896 | 1 |
| 1169 | +900 | 1 |
| 1170 | +904 | 1 |
| 1171 | +908 | 1 |
| 1172 | +912 | 1 |
| 1173 | +916 | 1 |
| 1174 | +920 | 1 |
| 1175 | +924 | 1 |
| 1176 | +928 | 1 |
| 1177 | +932 | 1 |
| 1178 | +936 | 1 |
| 1179 | +940 | 1 |
| 1180 | +944 | 1 |
| 1181 | +948 | 1 |
| 1182 | +952 | 1 |
| 1183 | +956 | 1 |
| 1184 | +960 | 1 |
| 1185 | +964 | 1 |
| 1186 | +968 | 1 |
| 1187 | +972 | 1 |
| 1188 | +976 | 1 |
| 1189 | +980 | 1 |
| 1190 | +984 | 1 |
| 1191 | +988 | 1 |
| 1192 | +992 | 1 |
| 1193 | +996 | 1 |
| 1194 | +1000 | 1 |
| 1195 | +1004 | 1 |
| 1196 | +1008 | 1 |
| 1197 | +1012 | 1 |
| 1198 | +1016 | 1 |
| 1199 | +1020 | 1 |
| 1200 | +1024 | 1 |
| 1201 | +1028 | 1 |
| 1202 | +1032 | 1 |
| 1203 | +1036 | 1 |
| 1204 | +1040 | 1 |
| 1205 | +1044 | 1 |
| 1206 | +1048 | 1 |
| 1207 | +1052 | 1 |
| 1208 | +1056 | 1 |
| 1209 | +1060 | 1 |
| 1210 | +1064 | 1 |
| 1211 | +1068 | 1 |
| 1212 | +1072 | 1 |
| 1213 | +1076 | 1 |
| 1214 | +1080 | 1 |
| 1215 | +1084 | 1 |
| 1216 | +1088 | 1 |
| 1217 | +1092 | 1 |
| 1218 | +1096 | 1 |
| 1219 | +1100 | 1 |
| 1220 | +1104 | 1 |
| 1221 | +1108 | 1 |
| 1222 | +1112 | 1 |
| 1223 | +1116 | 1 |
| 1224 | +1120 | 1 |
| 1225 | +1124 | 1 |
| 1226 | +1128 | 1 |
| 1227 | +1132 | 1 |
| 1228 | +1136 | 1 |
| 1229 | +1140 | 1 |
| 1230 | +1144 | 1 |
| 1231 | +1148 | 1 |
| 1232 | +1152 | 1 |
| 1233 | +1156 | 1 |
| 1234 | +1160 | 1 |
| 1235 | +1164 | 1 |
| 1236 | +1168 | 1 |
| 1237 | +1172 | 1 |
| 1238 | +1176 | 1 |
| 1239 | +1180 | 1 |
| 1240 | +1184 | 1 |
| 1241 | +1188 | 1 |
| 1242 | +1192 | 1 |
| 1243 | +1196 | 1 |
| 1244 | +1200 | 1 |
| 1245 | +1204 | 1 |
| 1246 | +1208 | 1 |
| 1247 | +1212 | 1 |
| 1248 | +1216 | 1 |
| 1249 | +1220 | 1 |
| 1250 | +1224 | 1 |
| 1251 | +1228 | 1 |
| 1252 | +1232 | 1 |
| 1253 | +1236 | 1 |
| 1254 | +1240 | 1 |
| 1255 | +1244 | 1 |
| 1256 | +1248 | 1 |
| 1257 | +1252 | 1 |
| 1258 | +1256 | 1 |
| 1259 | +1260 | 1 |
| 1260 | +1264 | 1 |
| 1261 | +1268 | 1 |
| 1262 | +1272 | 1 |
| 1263 | +1276 | 1 |
| 1264 | +1280 | 1 |
| 1265 | +1284 | 1 |
| 1266 | +1288 | 1 |
| 1267 | +1292 | 1 |
| 1268 | +1296 | 1 |
| 1269 | +1300 | 1 |
| 1270 | +1304 | 1 |
| 1271 | +1308 | 1 |
| 1272 | +1312 | 1 |
| 1273 | +1316 | 1 |
| 1274 | +1320 | 1 |
| 1275 | +1324 | 1 |
| 1276 | +1328 | 1 |
| 1277 | +1332 | 1 |
| 1278 | +1336 | 1 |
| 1279 | +1340 | 1 |
| 1280 | +1344 | 1 |
| 1281 | +1348 | 1 |
| 1282 | +1352 | 1 |
| 1283 | +1356 | 1 |
| 1284 | +1360 | 1 |
| 1285 | +1364 | 1 |
| 1286 | +1368 | 1 |
| 1287 | +1372 | 1 |
| 1288 | +1376 | 1 |
| 1289 | +1380 | 1 |
| 1290 | +1384 | 1 |
| 1291 | +1388 | 1 |
| 1292 | +1392 | 1 |
| 1293 | +1396 | 1 |
| 1294 | +1400 | 1 |
| 1295 | +1404 | 1 |
| 1296 | +1408 | 1 |
| 1297 | +1412 | 1 |
| 1298 | +1416 | 1 |
| 1299 | +1420 | 1 |
| 1300 | +1424 | 1 |
| 1301 | +1428 | 1 |
| 1302 | +1432 | 1 |
| 1303 | +1436 | 1 |
| 1304 | +1440 | 1 |
| 1305 | +1444 | 1 |
| 1306 | +1448 | 1 |
| 1307 | +1452 | 1 |
| 1308 | +1456 | 1 |
| 1309 | +1460 | 1 |
| 1310 | +1464 | 1 |
| 1311 | +1468 | 1 |
| 1312 | +1472 | 1 |
| 1313 | +1476 | 1 |
| 1314 | +1480 | 1 |
| 1315 | +1484 | 1 |
| 1316 | +1488 | 1 |
| 1317 | +1492 | 1 |
| 1318 | +1496 | 1 |
| 1319 | +1500 | 1 |
| 1320 | +1504 | 1 |
| 1321 | +1508 | 1 |
| 1322 | +1512 | 1 |
| 1323 | +1516 | 1 |
| 1324 | +1520 | 1 |
| 1325 | +1524 | 1 |
| 1326 | +1528 | 1 |
| 1327 | +1532 | 1 |
| 1328 | +1536 | 1 |
| 1329 | +1540 | 1 |
| 1330 | +1544 | 1 |
| 1331 | +1548 | 1 |
| 1332 | +1552 | 1 |
| 1333 | +1556 | 1 |
| 1334 | +1560 | 1 |
| 1335 | +1564 | 1 |
| 1336 | +1568 | 1 |
| 1337 | +1624 | 1 |
| 1338 | +1628 | 1 |
| 1339 | +1632 | 1 |
| 1340 | +1636 | 1 |
| 1341 | +1640 | 1 |
| 1342 | +1644 | 1 |
| 1343 | +1648 | 1 |
| 1344 | +1652 | 1 |
| 1345 | +1656 | 1 |
| 1346 | +1660 | 1 |
| 1347 | +1664 | 1 |
| 1348 | +1668 | 1 |
| 1349 | +1672 | 1 |
| 1350 | +1676 | 1 |
| 1351 | +1680 | 1 |
| 1352 | +1684 | 1 |
| 1353 | +1688 | 1 |
| 1354 | +1692 | 1 |
| 1355 | +1696 | 1 |
| 1356 | +1700 | 1 |

## 效果宏目录

C_Enchant定义 68061 行，完整解析失败 1 行；以下宏计数保留完整原始列中的数值宏类型，失败行仍有单独诊断，不被宣称可执行。宏包括事件、控制、表现及子效果，不能当作属性种类数。

2026-10-11源码处理入口快照：普通效果332种中42种有处理分支，另有商城9002；
合计43种，均按参数和链路限定支持，不等于完整实现。见[宏处理入口统计](../../validation/effect-macro-implementation-inventory-20261011.md)。

| 宏类型 | 槽位出现次数 | 有限定工厂解码器（仍检查参数） |
| --- | --- | --- |
| 1001 | 215 | False |
| 1002 | 236 | False |
| 1003 | 40 | False |
| 1004 | 485 | False |
| 1005 | 4 | False |
| 1014 | 1 | False |
| 1021 | 81 | False |
| 1023 | 2 | False |
| 1031 | 84 | False |
| 1070 | 1003 | False |
| 1071 | 2 | False |
| 1072 | 2 | False |
| 1073 | 2 | False |
| 1074 | 104 | False |
| 1075 | 7 | False |
| 1076 | 2390 | False |
| 1077 | 600 | False |
| 1078 | 662 | False |
| 1079 | 2 | False |
| 1080 | 22 | False |
| 1081 | 6185 | False |
| 1082 | 5812 | False |
| 1083 | 44 | False |
| 1084 | 1889 | False |
| 1085 | 14 | False |
| 1087 | 11 | False |
| 1092 | 461 | False |
| 1093 | 13 | False |
| 1120 | 14 | False |
| 1121 | 4 | False |
| 1122 | 20 | False |
| 1123 | 66 | False |
| 1124 | 9 | False |
| 1125 | 3 | False |
| 1801 | 16 | False |
| 1802 | 418 | False |
| 1803 | 10 | False |
| 1804 | 450 | False |
| 1805 | 182 | False |
| 1806 | 40 | False |
| 1807 | 134 | False |
| 1808 | 4 | False |
| 1809 | 245 | False |
| 1810 | 61 | False |
| 1811 | 7 | False |
| 1812 | 4 | False |
| 1813 | 2 | False |
| 1814 | 11 | False |
| 1815 | 4 | False |
| 1816 | 8 | False |
| 1821 | 250 | False |
| 1822 | 18 | False |
| 1823 | 2080 | False |
| 1825 | 1 | False |
| 1901 | 1 | False |
| 1903 | 3 | False |
| 1904 | 3 | False |
| 1905 | 12 | False |
| 1906 | 3 | False |
| 1913 | 171 | False |
| 1917 | 5 | False |
| 1920 | 2 | False |
| 1921 | 10 | False |
| 1995 | 106 | False |
| 1996 | 3 | False |
| 1997 | 44 | False |
| 1998 | 2 | False |
| 1999 | 790 | False |
| 2000 | 244 | False |
| 2001 | 175 | False |
| 2002 | 126 | False |
| 2003 | 111 | False |
| 2004 | 6 | False |
| 2005 | 2 | False |
| 2006 | 66 | False |
| 2011 | 2 | False |
| 2021 | 76 | False |
| 2022 | 88 | False |
| 2030 | 4 | False |
| 2031 | 423 | False |
| 2032 | 86 | False |
| 2033 | 2584 | False |
| 2034 | 3255 | False |
| 2035 | 4 | False |
| 2036 | 9 | False |
| 2037 | 126 | False |
| 2038 | 280 | False |
| 2039 | 497 | False |
| 2040 | 3 | False |
| 2041 | 680 | False |
| 2042 | 514 | False |
| 2043 | 1731 | True |
| 2044 | 879 | False |
| 2045 | 2 | False |
| 2046 | 900 | False |
| 2047 | 8 | False |
| 2048 | 52 | False |
| 2050 | 2088 | False |
| 2051 | 3490 | False |
| 2052 | 333 | False |
| 2053 | 25 | False |
| 2054 | 25 | False |
| 2055 | 3120 | False |
| 2056 | 4 | False |
| 2057 | 1 | False |
| 2058 | 4 | False |
| 2059 | 1014 | False |
| 2060 | 11 | False |
| 2061 | 1 | False |
| 2062 | 546 | False |
| 2068 | 83 | False |
| 2069 | 605 | False |
| 2070 | 3 | False |
| 2071 | 11 | False |
| 2072 | 971 | False |
| 2073 | 2 | False |
| 2074 | 13 | False |
| 2075 | 4 | False |
| 2077 | 54 | False |
| 2078 | 5 | False |
| 2081 | 3573 | False |
| 2082 | 2024 | False |
| 2083 | 43 | False |
| 2084 | 1 | False |
| 2085 | 6607 | True |
| 2086 | 337 | False |
| 2087 | 9 | False |
| 2088 | 157 | False |
| 2089 | 11 | False |
| 2090 | 24 | False |
| 2091 | 1960 | True |
| 2092 | 6 | False |
| 2093 | 5 | False |
| 2094 | 6 | False |
| 2095 | 6 | False |
| 2096 | 242 | False |
| 2097 | 2193 | False |
| 2099 | 2 | False |
| 2100 | 32 | False |
| 2101 | 296 | False |
| 2102 | 330 | False |
| 2103 | 24 | False |
| 2104 | 102 | False |
| 2105 | 19 | False |
| 2106 | 115 | False |
| 2107 | 32 | False |
| 2108 | 2 | False |
| 2110 | 19 | False |
| 2111 | 1009 | False |
| 2112 | 68 | False |
| 2113 | 71 | False |
| 2114 | 475 | False |
| 2115 | 48 | False |
| 2116 | 2 | False |
| 2121 | 5 | False |
| 2122 | 30 | False |
| 2123 | 22 | False |
| 2124 | 5 | False |
| 2130 | 43 | False |
| 2131 | 92 | False |
| 2132 | 285 | False |
| 2133 | 10 | False |
| 2134 | 95 | False |
| 2135 | 17 | False |
| 2136 | 24 | False |
| 2137 | 15 | False |
| 2138 | 5 | False |
| 2139 | 894 | False |
| 2140 | 6 | False |
| 2141 | 16 | False |
| 2142 | 3236 | False |
| 2143 | 18 | False |
| 2144 | 141 | False |
| 2146 | 27 | False |
| 2148 | 43 | False |
| 2149 | 21 | False |
| 2150 | 1 | False |
| 2153 | 157 | False |
| 2154 | 205 | False |
| 2155 | 28 | False |
| 2156 | 6 | False |
| 2157 | 60 | False |
| 2158 | 5 | False |
| 2160 | 18 | False |
| 2161 | 128 | False |
| 2162 | 20 | False |
| 2163 | 9 | False |
| 2164 | 8 | False |
| 2165 | 9 | False |
| 2166 | 7 | False |
| 2167 | 69 | False |
| 2168 | 7 | False |
| 2169 | 19 | False |
| 2171 | 18 | False |
| 2172 | 34 | False |
| 2173 | 12 | False |
| 2174 | 9 | False |
| 2177 | 9 | False |
| 2178 | 6 | False |
| 2180 | 701 | False |
| 2181 | 11 | False |
| 2182 | 37 | False |
| 2183 | 9 | False |
| 2184 | 9 | False |
| 2185 | 218 | False |
| 2186 | 41 | False |
| 2187 | 24 | False |
| 2201 | 14 | False |
| 2202 | 1769 | False |
| 2203 | 298 | False |
| 2204 | 362 | False |
| 2205 | 359 | False |
| 2206 | 325 | False |
| 2207 | 29 | False |
| 2208 | 280 | False |
| 2209 | 116 | False |
| 2210 | 533 | False |
| 2211 | 1048 | False |
| 2212 | 1 | False |
| 2213 | 1 | False |
| 2214 | 1066 | False |
| 2215 | 1068 | False |
| 2216 | 19 | False |
| 2217 | 124 | False |
| 2301 | 567 | False |
| 2302 | 27 | False |
| 2304 | 111 | False |
| 2305 | 6 | False |
| 2401 | 119 | False |
| 2501 | 10 | False |
| 2902 | 66 | False |
| 2911 | 254 | False |
| 2912 | 71 | False |
| 2914 | 438 | False |
| 2915 | 10 | False |
| 2916 | 56 | False |
| 2917 | 6 | False |
| 2918 | 75 | False |
| 2919 | 177 | False |
| 2920 | 85 | False |
| 2921 | 51 | False |
| 2923 | 3 | False |
| 2924 | 8 | False |
| 2926 | 4 | False |
| 3001 | 1850 | False |
| 3002 | 373 | False |
| 3013 | 3 | False |
| 3021 | 65 | False |
| 3023 | 38 | False |
| 3024 | 1237 | False |
| 3025 | 13 | False |
| 3026 | 1 | False |
| 3027 | 7 | False |
| 3028 | 5 | False |
| 3029 | 5 | False |
| 3030 | 1 | False |
| 3032 | 11 | False |
| 3033 | 4 | False |
| 3034 | 4 | False |
| 3035 | 1 | False |
| 3036 | 2 | False |
| 3037 | 2 | False |
| 3101 | 179 | False |
| 3102 | 112 | False |
| 3103 | 1680 | False |
| 3104 | 572 | False |
| 3105 | 20 | False |
| 3106 | 10 | False |
| 3107 | 99 | False |
| 3108 | 17 | False |
| 3109 | 16 | False |
| 3112 | 11 | False |
| 3113 | 9 | False |
| 3114 | 6 | False |
| 3115 | 5 | False |
| 3116 | 5 | False |
| 3117 | 8 | False |
| 3118 | 6 | False |
| 3119 | 8 | False |
| 3120 | 7 | False |
| 3121 | 3 | False |
| 3122 | 3 | False |
| 3201 | 24 | False |
| 3999 | 84 | False |
| 6004 | 185 | False |
| 6021 | 1 | False |
| 6024 | 1179 | False |
| 6025 | 23 | False |
| 6026 | 2 | False |
| 6040 | 3 | False |
| 7001 | 4308 | False |
| 7002 | 3216 | False |
| 7003 | 47 | False |
| 7004 | 2148 | False |
| 7005 | 29 | False |
| 7011 | 657 | False |
| 7014 | 17 | False |
| 7015 | 93 | False |
| 7016 | 26 | False |
| 7017 | 68 | False |
| 7018 | 7 | False |
| 7020 | 33 | False |
| 7021 | 9 | False |
| 7022 | 15 | False |
| 7023 | 20 | False |
| 7024 | 1 | False |
| 7699 | 4 | False |
| 8004 | 4 | False |
| 8005 | 33 | False |
| 8006 | 8 | False |
| 8009 | 16 | False |
| 8010 | 13 | False |
| 8012 | 120 | False |
| 8014 | 251 | False |
| 8015 | 502 | False |
| 8016 | 690 | False |
| 8019 | 33 | False |
| 8021 | 36 | False |
| 8029 | 8 | False |
| 8031 | 260 | False |
| 8032 | 15 | False |
| 8035 | 1 | False |
| 8036 | 1 | False |
| 8037 | 3 | False |
| 8038 | 1 | False |
| 9001 | 26 | False |
| 9010 | 2 | False |
| 9022 | 1 | False |
| 9030 | 1 | False |
| 9031 | 1 | False |
| 43273 | 1 | False |
| 46297 | 1 | False |

## 绑定诊断

- `panel.10.46`：healing-display-uses-separate-branch; direct-float-binding-unqualified
- `C_Enchant.ini/86164/sourceRow35476`：invalid-current-effect-input: The input string '10/2' was not in a correct format.
- `C_Enchant.ini/86164/sourceRow35476/macroSlot2`：invalid-macro-kind:10/2

Native UI证据：0x1406CB270分组10/11/20/21；0x1406CD270读通用47项、武器126项、承伤30项、武器承伤63项。文本数组0x1414DE400、0x1414DE4C0、0x1414DE6C0；武器承伤更新取0x1414DE6C8[index30..92]。

所有查询通过只读ClientResourceCatalog/ClientCombatEffectCatalog，名称和效果不建立运行时JSON/CSV副本。实现、特殊显示入口和待验证范围见[工厂说明](player-attribute-factory-20261010.md)。
