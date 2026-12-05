-- Explicit business schema22 -> 23 structure. The caller validates and converts every legacy JSON row atomically.
ALTER TABLE character_progress ADD COLUMN level BIGINT NOT NULL DEFAULT 1 CHECK(level BETWEEN 1 AND 65535);
ALTER TABLE character_progress ADD COLUMN experience_low BIGINT NOT NULL DEFAULT 0 CHECK(experience_low BETWEEN 0 AND 4294967295);
ALTER TABLE character_progress ADD COLUMN experience_high BIGINT NOT NULL DEFAULT 0 CHECK(experience_high BETWEEN 0 AND 4294967295);
ALTER TABLE character_progress ADD COLUMN secondary_class_mask BIGINT NOT NULL DEFAULT 0 CHECK(secondary_class_mask=0 OR (secondary_class_mask BETWEEN 1 AND 1048576 AND (secondary_class_mask & (secondary_class_mask-1))=0));
ALTER TABLE character_progress ADD COLUMN secondary_class_unlocked BIGINT NOT NULL DEFAULT 0 CHECK(secondary_class_unlocked IN(0,1));
ALTER TABLE character_progress ADD COLUMN character_state_flags BIGINT CHECK(character_state_flags BETWEEN 0 AND 4294967295);
ALTER TABLE character_progress ADD COLUMN weapon_class_change_ready_utc_ms BIGINT NOT NULL DEFAULT 0 CHECK(weapon_class_change_ready_utc_ms>=0);
ALTER TABLE character_progress ADD COLUMN eudemon_stage BIGINT NOT NULL DEFAULT -1 CHECK(eudemon_stage BETWEEN -1 AND 4);
ALTER TABLE character_progress ADD COLUMN hud_panel_id BIGINT NOT NULL DEFAULT 1 CHECK(hud_panel_id BETWEEN 0 AND 65535);
CREATE TABLE character_vitals(
    character_id BIGINT PRIMARY KEY REFERENCES characters(id),
    current_hp BIGINT NOT NULL CHECK(current_hp BETWEEN 0 AND 4294967295),
    max_hp BIGINT NOT NULL CHECK(max_hp BETWEEN 0 AND 4294967295),
    actor_flags BIGINT NOT NULL CHECK(actor_flags BETWEEN 0 AND 4294967295),
    survival_ghost_mode BIGINT NOT NULL CHECK(survival_ghost_mode BETWEEN 0 AND 65535));
CREATE TABLE character_stat_points(
    character_id BIGINT PRIMARY KEY REFERENCES characters(id),
    earned_attack BIGINT NOT NULL CHECK(earned_attack BETWEEN 0 AND 32767),
    earned_defence BIGINT NOT NULL CHECK(earned_defence BETWEEN 0 AND 32767),
    damage BIGINT NOT NULL CHECK(damage BETWEEN 0 AND 99),
    critical BIGINT NOT NULL CHECK(critical BETWEEN 0 AND 99),
    speed BIGINT NOT NULL CHECK(speed BETWEEN 0 AND 99),
    hp BIGINT NOT NULL CHECK(hp BETWEEN 0 AND 99),
    defence BIGINT NOT NULL CHECK(defence BETWEEN 0 AND 99),
    dodge BIGINT NOT NULL CHECK(dodge BETWEEN 0 AND 99),
    CHECK(damage+critical+speed<=earned_attack), CHECK(hp+defence+dodge<=earned_defence));
CREATE TABLE character_adventure_road_nodes(
    character_id BIGINT NOT NULL REFERENCES characters(id),
    node_id BIGINT NOT NULL CHECK(node_id BETWEEN 0 AND 4294967295),
    ordinal BIGINT NOT NULL CHECK(ordinal>=0), PRIMARY KEY(character_id,node_id), UNIQUE(character_id,ordinal));
CREATE TABLE character_quest_disabled_missions(
    character_id BIGINT NOT NULL REFERENCES characters(id),
    mission_id BIGINT NOT NULL CHECK(mission_id BETWEEN 0 AND 4294967295),
    ordinal BIGINT NOT NULL CHECK(ordinal>=0), PRIMARY KEY(character_id,mission_id), UNIQUE(character_id,ordinal));
CREATE TABLE character_quest_revive_points(
    character_id BIGINT PRIMARY KEY REFERENCES characters(id),
    map_client_id BIGINT NOT NULL CHECK(map_client_id BETWEEN 0 AND 4294967295),
    node_id BIGINT NOT NULL CHECK(node_id BETWEEN 0 AND 4294967295));
CREATE VIEW character_profile_snapshots AS
SELECT p.character_id,p.profile_json || jsonb_build_object(
    'ClassMask',c.class_id,'Level',p.level,'Experience',p.experience_high::numeric*4294967296+p.experience_low,
    'CurrentHp',v.current_hp,'MaxHp',v.max_hp,'ActorFlags',v.actor_flags,'SurvivalGhostMode',v.survival_ghost_mode,
    'SecondaryClassMask',p.secondary_class_mask,'SecondaryClassUnlocked',p.secondary_class_unlocked=1,
    'CharacterStateFlags',p.character_state_flags,'WeaponClassChangeReadyUtcMs',p.weapon_class_change_ready_utc_ms,
    'PacketField176',CASE WHEN p.eudemon_stage=-1 THEN 65535 ELSE p.eudemon_stage END,'HudPanelId',p.hud_panel_id,
    'StatPoints',jsonb_build_object('EarnedAttack',s.earned_attack,'EarnedDefence',s.earned_defence,'Damage',s.damage,
        'Critical',s.critical,'Speed',s.speed,'Hp',s.hp,'Defence',s.defence,'Dodge',s.dodge),
    'AdventureRoadNodes',COALESCE((SELECT jsonb_agg(n.node_id ORDER BY n.ordinal) FROM character_adventure_road_nodes n WHERE n.character_id=p.character_id),'[]'::jsonb),
    'QuestDisabledMissions',COALESCE((SELECT jsonb_agg(q.mission_id ORDER BY q.ordinal) FROM character_quest_disabled_missions q WHERE q.character_id=p.character_id),'[]'::jsonb),
    'QuestRevivePoint',(SELECT jsonb_build_object('MapClientId',r.map_client_id,'NodeId',r.node_id) FROM character_quest_revive_points r WHERE r.character_id=p.character_id)) AS profile_json
FROM character_progress p JOIN characters c ON c.id=p.character_id
JOIN character_vitals v ON v.character_id=p.character_id JOIN character_stat_points s ON s.character_id=p.character_id;
