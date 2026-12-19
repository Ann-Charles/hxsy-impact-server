#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdio.h>
#include <stdint.h>
#include <string.h>
#include "local_hp_hud.c"
static void QuestArrivalTick(void);
#include "local_bank_ui.c"
#include "local_quest_arrival.c"
#include "local_selection_notice.c"

// .58 MCP: Native_SetLoginDataCB registers sub_14033E700(char*, char*).
// A Windows x64 C bridge is required because the game loads a native SDK DLL.
typedef void (*LoginCallback)(const char *, const char *);
static LoginCallback login_callback;
static UINT_PTR login_timer;
static char pending_account[33];
static char pending_payload[192];
#define API __declspec(dllexport)

static void CancelPendingLogin(void)
{
    if (login_timer) KillTimer(NULL, login_timer);
    login_timer = 0;
}

static VOID CALLBACK DeliverLogin(HWND window, UINT message, UINT_PTR timer, DWORD time)
{
    (void)window; (void)message; (void)time;
    KillTimer(NULL, timer);
    if (timer != login_timer) return;
    login_timer = 0;
    if (!login_callback) return;
    login_callback(pending_account, pending_payload);
    FILE *log = fopen("local-platform.log", "a");
    if (log) { fputs("Local login callback delivered.\n", log); fclose(log); }
}

API void Native_SetLoginDataCB(LoginCallback callback)
{
    CancelPendingLogin();
    login_callback = callback;
}
API const char *Native_GetDeviceID(void) { return "impact-local-device"; }
API const char *Native_GetDeviceLang(void) { return "TW"; }
API const char *Native_LanguageTranslate(int language) { (void)language; return "TW"; }

API void Native_Login(void)
{
    CancelPendingLogin();
    char account[33], token[65], expected[MAX_PATH], current[MAX_PATH], line[256] = {0};
    DWORD length = GetEnvironmentVariableA("IMPACT_LOCAL_ACCOUNT", account, sizeof(account));
    DWORD root_length = GetEnvironmentVariableA("IMPACT_LOCAL_ROOT", expected, sizeof(expected));
    DWORD token_length = GetEnvironmentVariableA("IMPACT_LOCAL_TOKEN", token, sizeof(token));
    // Account/path may come from private settings; the one-use login ticket is
    // supplied only by the launcher and is never stored in the INI or logs.
    if (!length) length = GetPrivateProfileStringA("Local", "Account", "", account, sizeof(account), ".\\impact-local.ini");
    if (!root_length) root_length = GetPrivateProfileStringA("Local", "Runtime", "", expected, sizeof(expected), ".\\impact-local.ini");
    if (!length || length >= sizeof(account) || token_length != 64 || !root_length || root_length >= sizeof(expected) ||
        !GetCurrentDirectoryA(sizeof(current), current) || _stricmp(expected, current) != 0 || !login_callback)
        return;
    for (DWORD index = 0; index < length; index++)
        if (!((account[index] >= 'a' && account[index] <= 'z') || (account[index] >= 'A' && account[index] <= 'Z') ||
              (account[index] >= '0' && account[index] <= '9'))) return;
    for (DWORD index = 0; index < token_length; index++)
        if (!((token[index] >= '0' && token[index] <= '9') || (token[index] >= 'A' && token[index] <= 'F') ||
              (token[index] >= 'a' && token[index] <= 'f'))) return;
    FILE *configuration = fopen("connect.ini", "r");
    if (!configuration) return;
    int has_server = fgets(line, sizeof(line), configuration) != NULL;
    fclose(configuration);
    line[strcspn(line, "\r\n")] = '\0';
    char expected_endpoint[96], expected_line[112];
    DWORD ep_length = GetEnvironmentVariableA("IMPACT_SERVER_ENDPOINT", expected_endpoint, sizeof(expected_endpoint));
    if (ep_length > 0 && ep_length < sizeof(expected_endpoint))
        snprintf(expected_line, sizeof(expected_line), "Server=%s", expected_endpoint);
    else
        snprintf(expected_line, sizeof(expected_line), "Server=127.0.0.1,6546");
    if (!has_server || strcmp(line, expected_line) != 0) return;
    memcpy(pending_account, account, length + 1);
    snprintf(pending_payload, sizeof(pending_payload),
        "{\"token\":\"%s\",\"clientip\":\"127.0.0.1\",\"default_server\":\"0\"}", token);
    // The caller clears SDK login state after Native_Login returns. Deliver on
    // its next UI message cycle, on this same thread, after that reset finishes.
    login_timer = SetTimer(NULL, 0, 50, DeliverLogin);
}

// Unused local platform features have no side effects and never contact the platform.
// The export names were obtained through IDA MCP from the client's GetProcAddress strings.
#define EMPTY(name) API uintptr_t name(void) { return 0; }
EMPTY(Native_Init)
EMPTY(Native_Steam_Init)
EMPTY(Native_Steam_Poll)
EMPTY(Native_SavePictureToAlbum)
EMPTY(Native_SetIAPPurchaseSuccessCB)
EMPTY(Native_SetIAPPurchaseFailCB)
EMPTY(Native_SetFirstViewFinishCB)
EMPTY(Native_SetFloatBallHideCB)
EMPTY(Native_SetAgreeViewOKCB)
EMPTY(Native_SetAgeViewQuotaCB)
EMPTY(Native_SetBatteryStateCB)
EMPTY(Native_SetOtherEventsCB)
EMPTY(Native_SetGVoiceEventsCB)
EMPTY(Native_SetStorageCloudCB)
EMPTY(Native_SetNetEaseSDKCB)
EMPTY(Native_ShowEnv)
EMPTY(Native_SetEnv)
EMPTY(Native_GameStart)
EMPTY(Native_OpenWebViewTarget)
EMPTY(Native_EventLog_ShowServerList)
EMPTY(Native_EventLog_SelectServer)
EMPTY(Native_EventLog_ClickEnterWorld)
API void Native_EventLog_GetCharacterList(void) { SelectionInstallNotice(); }
EMPTY(Native_EventLog_ClickCreateCharacter)
EMPTY(Native_EventLog_CreateCharacterSucceed)
API void Native_EventLog_EnterMainScene(void) { HudScheduleInitialization(); BankScheduleRefresh(); }
EMPTY(Native_EventLog)
EMPTY(Native_EventLog_purchase_showlist)
EMPTY(Native_EventLog_TapToStart)
EMPTY(Native_SetLanguage)
EMPTY(Native_Recaptcha)
EMPTY(Native_ShowAIHelp)
EMPTY(Native_Steam_GetAuthSessionTicket)
EMPTY(Native_ShowAgeView)
EMPTY(Native_EventLogS)
EMPTY(Native_GameExtraData)
API void Native_FirstViewLogined(void) { HudScheduleInitialization(); BankScheduleRefresh(); }
