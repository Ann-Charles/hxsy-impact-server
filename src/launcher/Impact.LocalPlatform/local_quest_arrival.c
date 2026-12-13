// Current .63 only; invoked on the existing, hash-pinned SDK UI refresh turn.
// MCP E32C60/D84E0: ItemCollect starts a coordinate path without a gather action.
// Retain an actual task-row click, then use ordinary native interaction once.
// No proximity-only automation, synthetic rewards, movement or asset writes.
#include <math.h>
typedef struct { char data[16]; size_t length, capacity; } QuestNativeString;
typedef struct {
    uintptr_t player, owner, definition;
    uint32_t mission, target;
    uint16_t map;
    unsigned kind, stable;
    float x, y, last_x, last_y;
    ULONGLONG started, last_progress;
} QuestArrivalIntent;
static QuestArrivalIntent quest_arrival;
static uintptr_t quest_transport_player, quest_transport_widget;

static unsigned QuestParameter(unsigned id)
{
    uintptr_t manager = HudPointer(bank_ui_base + 0x1f75b68), getter = HudPointer(HudPointer(manager) + 1064);
    typedef unsigned (*Parameter)(uintptr_t, unsigned);
    return HudReadable(getter, 1) ? ((Parameter)getter)(manager, id) : 0;
}

static int QuestTransportUnlocked(uintptr_t data, uint16_t mission)
{
    uintptr_t list = HudPointer(data + 3560), head = HudPointer(list + 16), node = HudPointer(head + 8), found = head;
    unsigned char nil = 1; uint16_t key = 0, status = 0;
    for (unsigned depth = 0; depth < 64 && HudRead(node + 25, &nil, 1) && !nil; ++depth) {
        if (!HudRead(node + 26, &key, 2)) return 0;
        if (key >= mission) { found = node; node = HudPointer(node); }
        else node = HudPointer(node + 16);
    }
    return found != head && HudRead(found + 26, &key, 2) && key == mission
        && HudRead(found + 28, &status, 2) && status == 1;
}

// Native6C6EC0 hides AutoTransport until Parameter1204 is completed, even
// when the character owns paid stones. Keep the native checkbox and click
// handler; expose the server's creation-time novice benefit and paid stones.
static void QuestTransportOption(uintptr_t trace, uintptr_t player)
{
    uintptr_t widget = HudPointer(trace + 600), data = HudPointer(player + 24), inventory = HudPointer(data + 3544);
    if (!HudReadable(widget, 961) || !inventory) return;
    typedef uint16_t (*Count)(uintptr_t, uint16_t, unsigned, unsigned char);
    typedef void (*State)(uintptr_t, unsigned char);
    unsigned normal = QuestParameter(1202), limited = QuestParameter(1203), owned = 0;
    if (normal) owned += ((Count)(bank_ui_base + 0x4b00c0))(inventory, 0, normal, 0);
    if (limited) owned += ((Count)(bank_ui_base + 0x4b00c0))(inventory, 0, limited, 0);
    uint32_t level = 0;
    unsigned free_limit = QuestParameter(1201);
    // Current C98780 reads this same native level for transport eligibility.
    int novice = HudRead(data + 12, &level, 4) && level > 0 && level < free_limit;
    int eligible = novice || owned || QuestTransportUnlocked(data, (uint16_t)QuestParameter(1204));
    ((State)(bank_ui_base + 0xf6c9b0))(widget, eligible ? 1 : 0);
    if (!eligible) { quest_transport_widget = 0; return; }
    // User-selected automatic transport also applies to nearby goals. The
    // original P1165=80 client shortcut silently changes checked travel into
    // walking. This changes UI request routing only; Game still validates the
    // actual task, destination, movement state, novice Buff and stone cost.
    *(uint32_t *)(trace + 632) = 0;
    if (quest_transport_player == player && quest_transport_widget == widget) return;
    quest_transport_player = player; quest_transport_widget = widget;
    unsigned char selected = GetPrivateProfileIntA("AutoTransportSetting", "AutoTransport", 1, ".\\User.ini") != 0;
    // Native setter raises CheckStateChanged ->6B7D70, updating trace+388
    // and User.ini. Do not overwrite the user's later checkbox changes.
    ((State)(bank_ui_base + 0xf93940))(widget, selected);
    // F93940 emits CheckStateChanged only when the checkbox value changes.
    // The layout can already have the saved check while trace+388 is still0.
    // Synchronize through the original handler once, rather than leaving the
    // visible check disconnected from the actual task-click routing option.
    unsigned char enabled = 0;
    if (HudRead(trace + 388, &enabled, 1) && enabled != selected) {
        struct { uintptr_t prefix[2], window; } event = { {0, 0}, widget };
        typedef unsigned char (*Changed)(uintptr_t, const void *);
        ((Changed)(bank_ui_base + 0x6b7d70))(trace, &event);
    }
    FILE *log = fopen("local-platform.log", "a");
    if (log) { fprintf(log, "Task auto transport option: owned_stones=%u; selected=%u; distance_squared=%u.\n",
        owned, selected, *(uint32_t *)(trace + 632)); fclose(log); }
}

static uintptr_t QuestProperty(uintptr_t widget, const char *name)
{
    QuestNativeString key = { {0}, strlen(name), 15 };
    if (key.length > 15 || !HudReadable(widget, 552)) return 0;
    memcpy(key.data, name, key.length);
    typedef uintptr_t (*ReadProperty)(uintptr_t, const void *);
    return ((ReadProperty)(bank_ui_base + 0xf66620))(widget, &key);
}

static uintptr_t QuestPlayer(void)
{
    typedef uintptr_t (*NoArgs)(void);
    typedef uintptr_t (*GetPlayer)(uintptr_t);
    return ((GetPlayer)(bank_ui_base + 0x3e3770))(((NoArgs)(bank_ui_base + 0x2ff2d0))());
}

// Native MSVC tree lower_bound for the original ItemCollect item/node/XY map.
static uintptr_t QuestCollectionNode(uintptr_t definition, uint32_t item)
{
    uintptr_t head = HudPointer(definition), node = HudPointer(head + 8), found = head;
    unsigned char nil = 1; uint32_t key = 0;
    for (unsigned depth = 0; depth < 64 && HudRead(node + 25, &nil, 1) && !nil; ++depth) {
        if (!HudRead(node + 28, &key, 4)) return 0;
        if (key >= item) { found = node; node = HudPointer(node); }
        else node = HudPointer(node + 16);
    }
    if (found == head || !HudRead(found + 28, &key, 4) || key != item) return 0;
    return found;
}

static unsigned char QuestRememberClick(uintptr_t owner, uintptr_t event)
{
    uintptr_t widget = HudPointer(event + 16), definition = HudPointer(owner + 200), player = QuestPlayer();
    uint32_t target = 0, mission = 0; uint16_t map = 0;
    if (!HudRead(widget + 516, &target, 4) || !target || !HudRead(definition + 32, &mission, 4)
        || !mission || !HudRead(HudPointer(player + 24) + 3500, &map, 2)) return 0;
    uintptr_t search = QuestProperty(widget, "search");
    {
        QuestNativeString trace_name = { "QuestTraceWnd", 13, 15 };
        typedef uintptr_t (*Lookup)(void *);
        uintptr_t trace = ((Lookup)(bank_ui_base + 0x56f4c0))(&trace_name);
        unsigned char enabled = 0;
        HudRead(trace + 388, &enabled, 1);
        FILE *log = fopen("local-platform.log", "a");
        if (log) { fprintf(log, "Task goal click: mission=%u; target=%u; map=%u; auto_transport=%u.\n", mission, target, map, enabled); fclose(log); }
    }
    unsigned kind = BankNativeText(search, "Npc") ? 1 : BankNativeText(search, "ItemCollect") ? 2 : 0;
    if (!kind && BankNativeText(search, "monster")) {
        uintptr_t manager = HudPointer(bank_ui_base + 0x1f75b68), lookup = HudPointer(HudPointer(manager) + 1536);
        typedef uintptr_t (*Biology)(uintptr_t, unsigned);
        uint64_t flags = 0;
        if (HudReadable(lookup, 1)) {
            uintptr_t biology = ((Biology)lookup)(manager, target);
            if (HudRead(biology + 160, &flags, 8) && (flags & 0x40000)) kind = 3;
        }
    }
    // Other explicit target clicks cancel the pending action as well.
    memset(&quest_arrival, 0, sizeof(quest_arrival));
    if (!kind) return 0;
    float point[2] = {0, 0};
    if (kind == 1 || kind == 3) {
        float distance = 0;
        typedef unsigned char (*NpcPosition)(uintptr_t, unsigned, uint16_t, float *, float *);
        if (!((NpcPosition)(bank_ui_base + 0x3c6c10))(player, target, map, point, &distance)) return 0;
    } else {
        uintptr_t node = QuestCollectionNode(definition, target); uint32_t destination_map = 0;
        if (!node || !HudRead(node + 36, &destination_map, 4) || destination_map != map
            || !HudRead(node + 40, point, sizeof(point))) return 0;
    }
    if (!isfinite(point[0]) || !isfinite(point[1]) || point[0] < 0 || point[1] < 0) return 0;
    quest_arrival = (QuestArrivalIntent){ .player=player, .owner=owner, .definition=definition,
        .mission=mission, .target=target, .map=map, .kind=kind, .x=point[0], .y=point[1],
        .last_x=-1, .last_y=-1, .started=GetTickCount64(), .last_progress=GetTickCount64() };
    FILE *log = fopen("local-platform.log", "a");
    if (log) { fprintf(log, "Quest arrival armed: mission=%u; kind=%u; target=%u; map=%u; goal=%.3f,%.3f.\n",
        mission, kind, target, map, point[0], point[1]); fclose(log); }
    return 0; // Preserve the original CEGUI task handler's result.
}

static void QuestSubscribe(uintptr_t owner, uintptr_t widget)
{
    if (!HudReadable(widget, 552) || BankNativeText(QuestProperty(widget, "ImpactArrival"), "1")) return;
    uintptr_t event_set = widget + 32, subscribe = HudPointer(HudPointer(event_set) + 16);
    if (!HudReadable(subscribe, 1)) return;
    uintptr_t functor[4] = { bank_ui_base + 0x14e7c48, (uintptr_t)&QuestRememberClick, owner, 0 }, connection[2] = {0,0};
    typedef void (*Subscribe)(uintptr_t, uintptr_t *, uintptr_t, const void *);
    // Native E35C80 text uses MouseClick; transport buttons use Clicked.
    ((Subscribe)subscribe)(event_set, connection, bank_ui_base + 0x174b908, functor);
    if (!connection[0]) return;
    QuestNativeString key = { "ImpactArrival", 13, 15 }, value = { "1", 1, 15 };
    typedef void (*SetProperty)(uintptr_t, const void *, const void *);
    ((SetProperty)(bank_ui_base + 0xf6c790))(widget, &key, &value);
    if (HudReadable(connection[1], sizeof(LONG)) && InterlockedDecrement((volatile LONG *)connection[1]) == 0) {
        typedef void (*Release)(uintptr_t);
        ((Release)(bank_ui_base + 0xf980f0))(connection[0]);
        ((Release)(bank_ui_base + 0x1f2344))(connection[0]);
        ((Release)(bank_ui_base + 0x1f2344))(connection[1]);
    }
}

static void QuestWatchRows(uintptr_t trace)
{
    for (unsigned offset = 312; offset <= 360; offset += 24) {
        uintptr_t begin = HudPointer(trace + offset), end = HudPointer(trace + offset + 8);
        if (end < begin || end - begin > 256 * sizeof(uintptr_t)) continue;
        for (uintptr_t p = begin; p < end; p += 8) {
            uintptr_t owner = HudPointer(p), rows = HudPointer(owner + 112), last = HudPointer(owner + 120);
            if (!HudReadable(owner, 208) || last < rows || last - rows > 128 * sizeof(uintptr_t)) continue;
            for (uintptr_t r = rows; r < last; r += 8) {
                uintptr_t row = HudPointer(r), widget = HudPointer(row + 8);
                if (HudReadable(widget, 552)) QuestSubscribe(owner, widget);
            }
        }
    }
}

static void QuestArrivalTick(void)
{
    QuestNativeString name = { "QuestTraceWnd", 13, 15 };
    typedef uintptr_t (*Lookup)(void *);
    typedef uintptr_t (*Position)(uintptr_t);
    uintptr_t trace = ((Lookup)(bank_ui_base + 0x56f4c0))(&name);
    if (!HudReadable(trace, 640)) { memset(&quest_arrival, 0, sizeof(quest_arrival)); return; }
    QuestTransportOption(trace, QuestPlayer());
    QuestWatchRows(trace);
    QuestArrivalIntent *intent = &quest_arrival;
    if (!intent->kind) return;
    uintptr_t player = QuestPlayer(), data = HudPointer(player + 24);
    uint16_t map = 0; uint32_t mission = 0; float hp = 0, pos[2] = {0,0};
    ULONGLONG age = GetTickCount64() - intent->started;
    if (age > 120000 || player != intent->player || !HudRead(data + 3500, &map, 2) || map != intent->map
        || HudPointer(intent->owner + 200) != intent->definition || !HudRead(intent->definition + 32, &mission, 4)
        || mission != intent->mission || !HudRead(data + 16, &hp, 4) || hp <= 0
        || !HudRead(((Position)(bank_ui_base + 0x3ee340))(player), pos, sizeof(pos))) {
        memset(intent, 0, sizeof(*intent)); return;
    }
    if (age < 300) return;
    if (fabsf(pos[0]-intent->last_x) >= .02f || fabsf(pos[1]-intent->last_y) >= .02f) {
        intent->stable=0; intent->last_progress=GetTickCount64();
    } else ++intent->stable;
    intent->last_x=pos[0]; intent->last_y=pos[1];
    float dx = pos[0] - intent->x, dy = pos[1] - intent->y;
    unsigned long long remaining = 0;
    if (!HudRead(bank_ui_base + 0x1763278, &remaining, 8)) return;
    if (remaining || dx*dx + dy*dy > 36.0f) {
        intent->stable = 0;
        // Native path ended far from its explicit target: interruption/cancel.
        if (!remaining && GetTickCount64()-intent->last_progress > 1000) memset(intent, 0, sizeof(*intent));
        return;
    }
    if (intent->stable < 2) return;
    typedef uintptr_t (*NoArgs)(void);
    uintptr_t world = ((NoArgs)(bank_ui_base + 0x2ff2d0))(), head = HudPointer(world + 1488), node = HudPointer(head);
    uintptr_t selected = 0; unsigned matches = 0;
    for (unsigned count = 0; node && node != head && count < 4096; ++count, node = HudPointer(node)) {
        uintptr_t actor = HudPointer(node + 24), vt = HudPointer(actor), definition = HudPointer(actor + 928);
        typedef unsigned (*Type)(uintptr_t);
        typedef unsigned (*Template)(uintptr_t);
        if (!HudReadable(actor, 936) || !HudReadable(vt, 400)) continue;
        unsigned type = ((Type)HudPointer(vt))(actor), flags = 0;
        if ((type & 0x13) != 0x13 || !HudRead(definition + 160, &flags, 4)) continue;
        float target[2];
        if (!HudRead(((Position)(bank_ui_base + 0x3ee340))(actor), target, sizeof(target))) continue;
        dx = target[0] - intent->x; dy = target[1] - intent->y;
        if (intent->kind == 1) {
            if (type != 51 || ((Template)(bank_ui_base + 0x45f960))(actor) != intent->target || dx*dx+dy*dy > 4.0f) continue;
        } else if (!(flags & 0x40000) || dx*dx+dy*dy > 4.0f
            || (intent->kind == 3 && ((Template)(bank_ui_base + 0x45f960))(actor) != intent->target)) continue;
        selected = actor; ++matches;
    }
    if (matches != 1) { if (age > 4000) memset(intent, 0, sizeof(*intent)); return; }
    uint32_t actor_id = 0;
    if (!HudRead(selected + 16, &actor_id, 4)) return;
    unsigned kind = intent->kind;
    memset(intent, 0, sizeof(*intent)); // Consume intent before any reentrant UI callback.
    if (kind == 1) {
        QuestNativeString npc_name = { "NpcTalkWnd", 10, 15 };
        uintptr_t talk = ((Lookup)(bank_ui_base + 0x56f4c0))(&npc_name); uint32_t pending = 0;
        typedef unsigned char (*Visible)(uintptr_t);
        if (HudReadable(talk, 792) && ((Visible)(bank_ui_base + 0x582f30))(talk)
            && HudRead(talk + 672, &pending, 4) && pending == actor_id) return;
        typedef uintptr_t (*Interact)(unsigned);
        ((Interact)(bank_ui_base + 0x390050))(actor_id);
    } else {
        uintptr_t control = HudPointer(player + 2768), action = HudPointer(HudPointer(control) + 376);
        typedef uintptr_t (*Gather)(uintptr_t, unsigned);
        if (!HudReadable(action, 1)) return;
        ((Gather)action)(control, actor_id);
    }
    FILE *log = fopen("local-platform.log", "a");
    if (log) { fprintf(log, "Quest arrival invoked ordinary native interaction: kind=%u; actor=%u.\n", kind, actor_id); fclose(log); }
}
