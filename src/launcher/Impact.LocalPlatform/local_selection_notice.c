// Local selection presentation for the pinned Impact18.0.1.63 copy only.
// MCP: 35754(u16) ->41B630 clears busy -> callback+48 at Network+176.
// 314D60 allocates that callback on the heap. Its complete table has52 entries.
// Keep the complete native table and its prefix, including slot47 logging.
// Replace only this presentation callback's vtable; never patch executable
// bytes, connection state, actor data or a native error's default behavior.
enum { SELECTION_NATIVE_CALLBACKS = 52 };
static uintptr_t selection_notice_storage[SELECTION_NATIVE_CALLBACKS + 1];
#define selection_notice_vtable (selection_notice_storage + 1)
static uintptr_t selection_notice_base;

typedef void (*SelectionFailure)(uintptr_t, int, uint16_t);
static void SelectionNotice(uintptr_t owner, int status, uint16_t code)
{
    if (status != 1 || (code != 60000 && code != 60001 && code != 60002)) {
        ((SelectionFailure)(selection_notice_base + 0x455510))(owner, status, code);
        return;
    }
    const wchar_t *text = code == 60002
        ? L"\u6b64\u8d26\u53f7\u5df2\u5728\u5176\u4ed6\u5ba2\u6237\u7aef\u767b\u5f55\uff0c\u5f53\u524d\u89d2\u8272\u5df2\u9000\u51fa\u3002\n\u89d2\u8272\u6570\u636e\u5df2\u4fdd\u5b58\u3002"
        : code == 60000
        ? L"\u6b64\u89d2\u8272\u5df2\u767b\u5f55\u3002\n\u70b9\u51fb\u786e\u5b9a\u540e\u4fdd\u7559\u5728\u9009\u89d2\u754c\u9762\u3002\n\u518d\u6b21\u70b9\u51fb\u8fdb\u5165\u6e38\u620f\uff0c\u5c06\u4fdd\u5b58\u5e76\u9000\u51fa\u65e7\u4f1a\u8bdd\uff0c\u7531\u5f53\u524d\u5ba2\u6237\u7aef\u63a5\u7ba1\u3002"
        : L"\u65e7\u4f1a\u8bdd\u4ecd\u5728\u4fdd\u5b58\u6216\u9000\u51fa\u4e2d\uff0c\u6682\u672a\u63a5\u7ba1\u3002\n\u8bf7\u7a0d\u540e\u518d\u6b21\u70b9\u51fb\u8fdb\u5165\u6e38\u620f\u3002";
    MessageBoxW(GetActiveWindow(), text, L"\u89d2\u8272\u767b\u5f55", MB_OK | MB_ICONINFORMATION);
    FILE *log = fopen("local-platform.log", "a");
    if (log) { fprintf(log, "Local selection notice: code=%u; retained character selection, no automatic enter.\n", code); fclose(log); }
}

static void SelectionInstallNotice(void)
{
    static const unsigned char expected[32] = {
        0xf4,0xdb,0x40,0xf6,0xdd,0x13,0xeb,0x4d,0x3c,0x36,0x6f,0x7f,0x0b,0x1a,0x52,0xa4,
        0xdc,0xa9,0xc2,0xe0,0x8f,0x6f,0x9a,0xb1,0xdf,0x89,0x42,0x8e,0x14,0x0b,0xc7,0xd2
    };
    static int checked, valid;
    if (!checked) { valid = LocalPinnedImage(expected); checked = 1; }
    if (!valid) return;
    uintptr_t base = (uintptr_t)GetModuleHandleW(NULL);
    uintptr_t network = HudPointer(base + 0x1f74768);
    uintptr_t callback = HudPointer(network + 176), table = HudPointer(callback);
    if (!callback || table == (uintptr_t)selection_notice_vtable) return;
    if (table != base + 0x14c8910 || !HudReadable(table - sizeof(uintptr_t), sizeof(selection_notice_storage))) return;
    MEMORY_BASIC_INFORMATION region;
    if (!VirtualQuery((void *)callback, &region, sizeof(region)) || region.State != MEM_COMMIT
        || (region.Protect & (PAGE_GUARD | PAGE_NOACCESS))
        || !(region.Protect & (PAGE_READWRITE | PAGE_WRITECOPY))) return;
    memcpy(selection_notice_storage, (void *)(table - sizeof(uintptr_t)), sizeof(selection_notice_storage));
    if (selection_notice_vtable[6] != base + 0x455510
        || selection_notice_vtable[47] != base + 0x455c00) return;
    selection_notice_base = base;
    selection_notice_vtable[6] = (uintptr_t)SelectionNotice;
    if (InterlockedCompareExchangePointer((void * volatile *)callback, selection_notice_vtable, (void *)table) == (void *)table) {
        FILE *log = fopen("local-platform.log", "a");
        if (log) { fprintf(log, "Local selection callback installed: all52 native entries and prefix retained; slot47 logger preserved.\n"); fclose(log); }
    }
}
