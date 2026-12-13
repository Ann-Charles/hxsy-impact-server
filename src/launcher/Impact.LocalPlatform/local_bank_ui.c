// Included after local_hp_hud.c. Current Impact18.0.1.63 only.
// Use the same native layout/label refresh as an actual personal-tab click.
// No code hooks, actor writes, container/item changes or fabricated capacity.
// MCP: StorageUI1001 ->140775CD0 leaves the constructor's120-slot count;
// tab click1407784D0 ->1407737E0 reads the actual character bank groups.
static UINT_PTR bank_ui_timer;
static uintptr_t bank_ui_base;
static uintptr_t bank_ui_previous;
static unsigned bank_ui_wait;
static uint32_t bank_ui_bag_templates[6];
static uint64_t bank_ui_contents_hash;

static void BankPersonalContents(uintptr_t tab, uint16_t capacity)
{
    // Personal774EA0 paints only the base group. 776020 updates counts when
    // leaving/choosing a bag, and never installs templates for new child cells.
    // Both native flat lookup6CD0 and address resolver6FF0 already cover every
    // personal group. Paint those real child records into their existing flat
    // UI controls with the same generic native item/icon path used by774AF0.
    // UI IDs500..505 belong to bag controls, not content cells.
    if (capacity > 500) return;
    typedef uintptr_t (*Player)(void);
    uintptr_t inventory = HudPointer(((Player)(bank_ui_base + 0x3e3da0))() + 3544);
    unsigned char busy[2] = { 0, 0 };
    if (!inventory || !HudRead(inventory + 744, busy, 2) || busy[0] || busy[1]) return;
    typedef unsigned char (*Locate)(uintptr_t, unsigned, uint16_t, uint16_t *, uint16_t *);
    typedef uintptr_t (*Item)(uintptr_t, uint16_t);
    typedef void (*Draw)(uintptr_t, uint16_t, uintptr_t);
    uint64_t hash = 1469598103934665603ULL ^ capacity;
    unsigned drawn = 0, occupied = 0;
    for (uint16_t flat = 0; flat < capacity; ++flat) {
        uint16_t group = 0, slot = 0;
        if (!((Locate)(bank_ui_base + 0x4b6ff0))(inventory, 4, flat, &group, &slot)
            || !group || group > 5) continue;
        uintptr_t item = ((Item)(bank_ui_base + 0x4b6cd0))(inventory, flat);
        if (!HudReadable(item, 130)) return;
        ((Draw)(bank_ui_base + 0x774af0))(tab, flat, item);
        uint32_t template_id = 0; uint16_t count = 0;
        if (!HudRead(item, &template_id, 4) || !HudRead(item + 56, &count, 2)) return;
        hash = (hash ^ flat ^ ((uint64_t)group << 48) ^ ((uint64_t)slot << 32)) * 1099511628211ULL;
        hash = (hash ^ template_id ^ ((uint64_t)count << 32)) * 1099511628211ULL;
        ++drawn; if (template_id) ++occupied;
    }
    if (hash != bank_ui_contents_hash) {
        bank_ui_contents_hash = hash;
        FILE *log = fopen("local-platform.log", "a");
        if (log) { fprintf(log, "Personal bank contents: rendered %u extension cells; %u occupied; capacity=%u; native kind4 flat addresses retained.\n",
            drawn, occupied, capacity); fclose(log); }
    }
}

static int BankNativeText(uintptr_t text, const char *expected)
{
    size_t length = 0, capacity = 0, wanted = strlen(expected);
    if (!HudRead(text + 16, &length, sizeof(length)) || !HudRead(text + 24, &capacity, sizeof(capacity))
        || length != wanted) return 0;
    uintptr_t value = capacity > 15 ? HudPointer(text) : text;
    return HudReadable(value, length) && memcmp((void *)value, expected, length) == 0;
}

static void BankDropLog(const char *stage, unsigned kind, unsigned group, unsigned slot, unsigned target)
{
    FILE *log = fopen("local-platform.log", "a");
    if (log) { fprintf(log, "Personal bank drop: %s; source=%u/%u/%u; target=5/4/%u.\n", stage, kind, group, slot, target); fclose(log); }
}

static unsigned char BankPersonalDrop(uintptr_t tab, uintptr_t event)
{
    // .63 777580's StorageBag branch calls76B730 only. Once bound (or when
    // no bind confirmation is needed), that helper returns0 and never sends
    // the move. Unlike the account branch, it has no BD680 fallback.
    uint16_t type = 1;
    uintptr_t target = HudPointer(event + 16), source = HudPointer(event + 24);
    unsigned target_id = 0, source_id = 0;
    if (!HudRead(tab + 384, &type, 2) || type != 0 || !target || !source
        || !HudRead(target + 516, &target_id, 4) || target_id < 501 || target_id > 505
        || !HudRead(source + 516, &source_id, 4)) return 0;
    struct { char text[16]; size_t length, capacity; } key = { "SlotType", 8, 15 };
    typedef uintptr_t (*Property)(uintptr_t, const void *);
    Property property = (Property)(bank_ui_base + 0xf66620);
    if (!BankNativeText(property(target, &key), "StorageBag")) return 0;
    uintptr_t source_type = property(source, &key);
    unsigned kind;
    uint16_t flat = 0, group = 0, slot = 0;
    if (BankNativeText(source_type, "BagSlotItem")) {
        struct { char text[16]; size_t length, capacity; } name = { "InventoryWndV2", 14, 15 };
        typedef uintptr_t (*Lookup)(const void *);
        uintptr_t inventory_ui = ((Lookup)(bank_ui_base + 0x56f4c0))(&name);
        if (!inventory_ui) return 0;
        typedef uint16_t (*Flat)(uintptr_t, unsigned);
        flat = ((Flat)(bank_ui_base + 0xc5aa90))(inventory_ui, source_id);
        kind = 0;
    } else if (BankNativeText(source_type, "StorageSlotItem")) {
        typedef uint16_t (*Flat)(uintptr_t, unsigned);
        flat = ((Flat)(bank_ui_base + 0x770200))(tab, source_id);
        kind = 4;
    } else return 0;
    typedef uintptr_t (*Player)(void);
    uintptr_t inventory = HudPointer(((Player)(bank_ui_base + 0x3e3da0))() + 3544);
    typedef unsigned char (*Locate)(uintptr_t, unsigned, unsigned, uint16_t *, uint16_t *);
    if (!inventory || !((Locate)(bank_ui_base + 0x4b6ff0))(inventory, kind, flat, &group, &slot)) return 0;
    typedef unsigned char (*Qualify)(uintptr_t, unsigned, unsigned, unsigned, unsigned);
    unsigned bag_slot = target_id - 500;
    if (!((Qualify)(bank_ui_base + 0x76f630))(tab, kind, group, slot, bag_slot)) {
        BankDropLog("native qualification refused", kind, group, slot, bag_slot); return 0;
    }
    typedef uintptr_t (*Item)(uintptr_t, unsigned, unsigned);
    uintptr_t item = ((Item)(bank_ui_base + (kind == 0 ? 0x4b6af0 : 0x4b6df0)))(inventory, group, slot);
    typedef uintptr_t (*Definition)(uintptr_t);
    uintptr_t definition = item ? ((Definition)(bank_ui_base + 0x4860b0))(item) : 0;
    uint32_t item_type = 0; uint64_t flags = 0; unsigned char bound = 0;
    if (!HudRead(definition + 376, &item_type, 4) || item_type != 56
        || !HudRead(definition + 392, &flags, 8) || !HudRead(item + 4, &bound, 1)) return 0;
    if ((flags & 0x200) && !(bound & 0x10)) {
        // The existing native subscriber owns the real bind-confirmation dialog.
        BankDropLog("native bind confirmation required", kind, group, slot, bag_slot); return 0;
    }
    typedef uintptr_t (*Move)(uintptr_t, unsigned, unsigned, unsigned, unsigned, unsigned, unsigned);
    ((Move)(bank_ui_base + 0x4bd680))(inventory, kind, slot, group, 5, bag_slot, 4);
    BankDropLog("sent native move fallback", kind, group, slot, bag_slot);
    return 1;
}

static void BankSubscribeDrop(uintptr_t tab, uintptr_t window)
{
    // Same native EventSet subscription and member-functor ABI as771FC0.
    // Add the missing no-confirmation path without replacing original handlers.
    uintptr_t event_set = window + 32, vtable = HudPointer(event_set);
    uintptr_t subscribe = HudPointer(vtable + 16);
    if (!subscribe) return;
    uintptr_t functor[4] = { bank_ui_base + 0x14e7c48, (uintptr_t)&BankPersonalDrop, tab, 0 };
    uintptr_t connection[2] = { 0, 0 };
    typedef void (*Subscribe)(uintptr_t, uintptr_t *, uintptr_t, const void *);
    ((Subscribe)subscribe)(event_set, connection, bank_ui_base + 0x1f6ab98, functor);
    FILE *log = fopen("local-platform.log", "a");
    if (log) { fprintf(log, "Personal bank drag fallback: native event subscription %s.\n", connection[0] ? "created" : "missing"); fclose(log); }
    // Release the returned connection reference exactly as native771FC0 does;
    // the event retains its own subscription. Use the client's allocator.
    if (connection[0] && HudReadable(connection[1], sizeof(LONG))
        && InterlockedDecrement((volatile LONG *)connection[1]) == 0) {
        typedef void (*Release)(uintptr_t);
        ((Release)(bank_ui_base + 0xf980f0))(connection[0]);
        ((Release)(bank_ui_base + 0x1f2344))(connection[0]);
        ((Release)(bank_ui_base + 0x1f2344))(connection[1]);
    }
}

// Current native CEGUI lookup accepts a const MSVC string and does not own it.
static uintptr_t BankFindWidget(uintptr_t root, const char *suffix)
{
    size_t length = 0, capacity = 0;
    if (!HudRead(root + 136, &length, sizeof(length)) || !HudRead(root + 144, &capacity, sizeof(capacity))
        || !length || length > 900) return 0;
    uintptr_t name = capacity > 15 ? HudPointer(root + 120) : root + 120;
    size_t tail = strlen(suffix);
    char path[1024];
    if (length + tail >= sizeof(path) || !HudReadable(name, length)) return 0;
    memcpy(path, (void *)name, length); memcpy(path + length, suffix, tail + 1);
    struct { char data[16]; size_t length, capacity; } native = { {0}, length + tail, sizeof(path) - 1 };
    char *buffer = path; memcpy(native.data, &buffer, sizeof(buffer));
    uintptr_t widget = 0;
    typedef unsigned char (*Find)(uintptr_t *, const void *);
    if (!((Find)(bank_ui_base + 0x559960))(&widget, &native) || !HudReadable(widget, 8)) return 0;
    return widget;
}

static void BankPersonalBags(uintptr_t tab)
{
    // User explicitly enabled personal expansion. The existing layout contains
    // six widgets, but constructor14076D370 skips their registration for type0.
    // Register them by the same native UI methods; assets remain server-owned.
    uintptr_t root = HudPointer(tab + 184), vtable = HudPointer(tab);
    typedef uintptr_t (*Icon)(uintptr_t, unsigned);
    typedef void (*Register)(uintptr_t, uintptr_t, unsigned, const void *);
    typedef void (*Show)(uintptr_t, unsigned char);
    typedef void (*One)(uintptr_t);
    typedef void (*SetId)(uintptr_t, unsigned);
    typedef void (*Property)(uintptr_t, const void *, const void *);
    typedef void (*Subscribe)(uintptr_t, uintptr_t);
    uintptr_t get_icon = HudPointer(vtable + 96), register_icon = HudPointer(vtable + 72);
    if (!root || !get_icon || !register_icon) return;
    struct { char text[16]; size_t length, capacity; } empty = { "", 0, 15 },
        key = { "SlotType", 8, 15 }, value = { "StorageBag", 10, 15 };
    unsigned registered = 0;
    for (unsigned i = 0; i < 6; ++i) {
        char suffix[80]; snprintf(suffix, sizeof(suffix), "/FunctionPanel/BagBackground/BagSlot%u", i);
        uintptr_t slot = BankFindWidget(root, suffix);
        if (!slot) return;
        if (!((Icon)get_icon)(tab, 500 + i)) {
            ((One)(bank_ui_base + 0x569a20))(slot);
            ((SetId)(bank_ui_base + 0xf6b4c0))(slot, 500 + i);
            ((Register)register_icon)(tab, slot, 500 + i, &empty);
            if (i) {
                ((Property)(bank_ui_base + 0xf6c790))(slot, &key, &value);
                ((Subscribe)(bank_ui_base + 0x126b90))(slot, bank_ui_base + 0x76ae90);
                ((Subscribe)(bank_ui_base + 0x112860))(slot, bank_ui_base + 0x76b610);
                BankSubscribeDrop(tab, slot);
            }
            ++registered;
        }
        if (!HudReadable(((Icon)get_icon)(tab, 500 + i), 241)) return;
        ((Show)(bank_ui_base + 0xf6c9b0))(slot, i != 0);
        // Native bag-selection refresh draws this real personal child group,
        // including slots beyond the base40. Event+16 is its source widget.
        uintptr_t event[3] = { 0, 0, slot };
        typedef unsigned char (*RefreshGroup)(uintptr_t, const void *);
        ((RefreshGroup)(bank_ui_base + 0x776020))(tab, event);
        // 776020 is a mouse-leave/selection refresh. An unhovered bag never
        // enters its icon update branch. Draw the actual kind5/group4 record
        // through774AF0, the ordinary native bag icon renderer, after it.
        typedef uintptr_t (*Player)(void);
        uintptr_t inventory = HudPointer(((Player)(bank_ui_base + 0x3e3da0))() + 3544);
        typedef uintptr_t (*Item)(uintptr_t, unsigned, unsigned);
        uintptr_t item = inventory ? ((Item)(bank_ui_base + 0x4b6650))(inventory, 4, i) : 0;
        if (HudReadable(item, 130)) {
            typedef void (*DrawBag)(uintptr_t, uint16_t, uintptr_t);
            ((DrawBag)(bank_ui_base + 0x774af0))(tab, (uint16_t)(500 + i), item);
            uint32_t template_id = 0;
            if (i && HudRead(item, &template_id, 4) && template_id != bank_ui_bag_templates[i]) {
                bank_ui_bag_templates[i] = template_id;
                FILE *log = fopen("local-platform.log", "a");
                if (log) { fprintf(log, "Personal bank bag icon: slot=%u; template=%u; rendered native group4 record.\n", i, template_id); fclose(log); }
            }
        }
    }
    const char *panels[] = { "/FunctionPanel/BagSlotBG", "/FunctionPanel/BagBackground" };
    for (unsigned i = 0; i < 2; ++i) {
        uintptr_t panel = BankFindWidget(root, panels[i]);
        if (panel) ((Show)(bank_ui_base + 0xf6c9b0))(panel, 1);
    }
    if (registered) {
        FILE *log = fopen("local-platform.log", "a");
        if (log) { fprintf(log, "Personal bank expansion: registered %u native bag widgets; kind5/group4, five owned bag slots.\n", registered); fclose(log); }
    }
}

static VOID CALLBACK BankRefresh(HWND window, UINT message, UINT_PTR timer, DWORD time)
{
    (void)window; (void)message; (void)time;
    if (timer != bank_ui_timer) return;
    // Bound the UI helper to two hours after each actual scene-entry callback.
    if (++bank_ui_wait > 72000) { KillTimer(NULL, timer); bank_ui_timer = 0; return; }
    QuestArrivalTick();
    // MSVC x64 std::string: inline16, length, capacity. Lookup does not create UI.
    struct { char text[16]; size_t length, capacity; } name = { "StorageUI", 9, 15 };
    typedef uintptr_t (*WindowLookup)(void *);
    typedef unsigned char (*Visible)(uintptr_t);
    typedef void (*Refresh)(uintptr_t);
    uintptr_t storage = ((WindowLookup)(bank_ui_base + 0x56f4c0))(&name);
    if (!HudReadable(storage, 490) || !((Visible)(bank_ui_base + 0x582f30))(storage)) {
        bank_ui_previous = 0;
        return;
    }
    uint16_t selected = 0;
    if (!HudRead(storage + 472, &selected, 2) || selected != 0) {
        bank_ui_previous = 0;
        return;
    }
    uintptr_t begin = HudPointer(storage + 352), end = HudPointer(storage + 360);
    if (end <= begin || end - begin > 8 * sizeof(uintptr_t)) return;
    uintptr_t tab = HudPointer(begin);
    uint16_t kind = 0;
    if (!HudReadable(tab, 458) || !HudRead(tab + 384, &kind, 2) || kind != 0) return;
    // Native1004/775CD0 recreates120 widgets even after a40-slot layout has
    // been applied. Reconcile again, then explicitly hide the surplus widgets;
    // 7737E0 skips its hide branch when the saved capacity has not changed.
    ((Refresh)(bank_ui_base + 0x7737e0))(tab);
    BankPersonalBags(tab);
    uint16_t capacity = 0, rows = 0;
    if (!HudRead(tab + 454, &capacity, 2) || !HudRead(tab + 456, &rows, 2)
        || capacity > 4096 || rows > 410) return;
    typedef void (*Show)(uintptr_t, unsigned char);
    typedef unsigned char (*FindFrame)(uintptr_t *, const void *);
    // .63 773A7C..773AE9 uses tab+320 -> window name(+120) and
    // IGetWindow(name + "/Item" + index). Virtual+96 finds only the inner
    // image: hiding it did not hide the parent border. Native personal pages
    // also skip the general hide loop's first120 parent frames entirely.
    uintptr_t root = HudPointer(tab + 320);
    size_t prefix_length = 0, prefix_capacity = 0;
    if (!HudRead(root + 136, &prefix_length, sizeof(prefix_length))
        || !HudRead(root + 144, &prefix_capacity, sizeof(prefix_capacity))
        || !prefix_length || prefix_length > 900) return;
    uintptr_t prefix = prefix_capacity > 15 ? HudPointer(root + 120) : root + 120;
    if (!HudReadable(prefix, prefix_length)) return;
    char frame_path[1024];
    memcpy(frame_path, (void *)prefix, prefix_length);
    unsigned hidden = 0;
    for (unsigned i = 0; i < (unsigned)rows * 10; ++i) {
        int added = snprintf(frame_path + prefix_length, sizeof(frame_path) - prefix_length, "/Item%u", i);
        if (added < 0 || (size_t)added >= sizeof(frame_path) - prefix_length) return;
        struct { char data[16]; size_t length, capacity; } frame_name = { {0}, prefix_length + (size_t)added, sizeof(frame_path) - 1 };
        char *path = frame_path;
        memcpy(frame_name.data, &path, sizeof(path));
        uintptr_t parent = 0;
        if (((FindFrame)(bank_ui_base + 0x559960))(&parent, &frame_name) && HudReadable(parent, 8)) {
            // Restore frames hidden at the previous smaller capacity as well.
            ((Show)(bank_ui_base + 0xf6c9b0))(parent, i < capacity);
            if (i >= capacity) ++hidden;
        }
    }
    if (bank_ui_previous != tab) {
        bank_ui_previous = tab;
        FILE *log = fopen("local-platform.log", "a");
        if (log) { fprintf(log, "Personal bank UI: capacity=%u, rows=%u; parent frames hidden=%u/%u.\n",
            capacity, rows, hidden, (unsigned)rows * 10 > capacity ? (unsigned)rows * 10 - capacity : 0); fclose(log); }
    }
    BankPersonalContents(tab, capacity);
    // The old personal refresh hardcodes120 in the label on every item update.
    // Reuse the general label formatter, which reads the rebuilt capacity.
    ((Refresh)(bank_ui_base + 0x775520))(tab);
}

static void BankScheduleRefresh(void)
{
    static const unsigned char expected[32] = {
        0xf4,0xdb,0x40,0xf6,0xdd,0x13,0xeb,0x4d,0x3c,0x36,0x6f,0x7f,0x0b,0x1a,0x52,0xa4,
        0xdc,0xa9,0xc2,0xe0,0x8f,0x6f,0x9a,0xb1,0xdf,0x89,0x42,0x8e,0x14,0x0b,0xc7,0xd2
    };
    static int checked, valid;
    if (!checked) { valid = LocalPinnedImage(expected); checked = 1; }
    if (!valid) return;
    if (bank_ui_timer) KillTimer(NULL, bank_ui_timer);
    bank_ui_base = (uintptr_t)GetModuleHandleW(NULL);
    bank_ui_wait = 0; bank_ui_previous = 0;
    bank_ui_timer = SetTimer(NULL, 0, 100, BankRefresh);
}
