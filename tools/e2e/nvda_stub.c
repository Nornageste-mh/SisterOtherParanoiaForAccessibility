/*
 * nvda_stub.c -- nvdaControllerClient.dll 的「静音捕获桩」（E2E 自动化专用）
 *
 * 目的
 *   模组以 P/Invoke 加载 nvdaControllerClient.dll，把要念的文字交给 NVDA。
 *   实机自动化测试时不能真的出声、也不能打扰用户机器上正在跑的 NVDA，
 *   于是用这个同名 DLL 顶替：testIfRunning() 返回 0（=NVDA 可用，模组会选中
 *   NVDA 后端），speakText()/speakSsml() 不发声，只把文字追加进 UTF-8 日志。
 *   这样「念了什么」变成可断言的文本，供驱动脚本做反馈式自动化。
 *
 * 日志
 *   路径按顺序解析：
 *     1) 环境变量 SOP_E2E_SPEECH_LOG（UTF-16，支持中文路径）
 *     2) %TEMP%\sop_e2e_speech_path.txt（同一份路径的旁路文件；游戏被 Steam
 *        重新拉起时不会继承我们的环境变量，所以必须靠它）
 *     3) %TEMP%\sop_e2e_speech.log
 *   每行： <tick>\t<KIND>\t<text>     （tick = GetTickCount64，毫秒）
 *   KIND: INIT / PROBE / SPEAK / SSML / CANCEL / BRAILLE / GETPID / SETCB
 *   文本内的 \ 换行 回车 制表 会被转义成 \\ \n \r \t，每行写完 fflush。
 *   INIT 行记录本 DLL 的完整路径与 pid —— 用来证明「到底哪一份 DLL 被加载了」
 *   （游戏根目录与 BepInEx\plugins\ 下各有一份，两份都会被替换成桩）。
 *
 * 构建
 *   D:\w64devkit\bin\gcc.exe -shared -O2 -Wall -Wextra -o nvdaControllerClient.dll nvda_stub.c
 *   或直接用 tools\e2e\build_stub.ps1。
 *
 * 注意：这是测试替身，不参与发布包，编译产物放 tools\e2e\bin\（已被 .gitignore 忽略）。
 */

#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <wchar.h>

#define STUB_LOG_ENV L"SOP_E2E_SPEECH_LOG"
#define STUB_LOG_DEFAULT L"sop_e2e_speech.log"
#define STUB_PATH_SIDECAR L"sop_e2e_speech_path.txt"

/* 读旁路文件：优先按 UTF-16LE BOM 解析，否则按 UTF-8 解析。 */
static BOOL read_sidecar(const wchar_t *path, wchar_t *out, DWORD outChars)
{
    FILE *fp = _wfopen(path, L"rb");
    if (!fp) return FALSE;

    static char buf[4096];
    size_t n = fread(buf, 1, sizeof(buf) - 1, fp);
    fclose(fp);
    if (n == 0) return FALSE;
    buf[n] = 0;

    out[0] = 0;
    if (n >= 2 && (unsigned char)buf[0] == 0xFF && (unsigned char)buf[1] == 0xFE) {
        size_t chars = (n - 2) / 2;
        if (chars + 1 > outChars) chars = outChars - 1;
        memcpy(out, buf + 2, chars * 2);
        out[chars] = 0;
    } else {
        size_t off = (n >= 3 && (unsigned char)buf[0] == 0xEF &&
                      (unsigned char)buf[1] == 0xBB && (unsigned char)buf[2] == 0xBF) ? 3 : 0;
        int w = MultiByteToWideChar(CP_UTF8, 0, buf + off, (int)(n - off), out, (int)outChars - 1);
        if (w <= 0) return FALSE;
        out[w] = 0;
    }

    /* 去掉尾部空白（PowerShell 写的文件常带换行） */
    size_t len = wcslen(out);
    while (len > 0) {
        wchar_t c = out[len - 1];
        if (c == L'\r' || c == L'\n' || c == L' ' || c == L'\t' || c == 0xFEFF) { out[--len] = 0; }
        else break;
    }
    return out[0] != 0;
}

static INIT_ONCE       g_once = INIT_ONCE_STATIC_INIT;
static CRITICAL_SECTION g_cs;
static FILE           *g_fp = NULL;
static wchar_t         g_logPath[MAX_PATH * 2];
static wchar_t         g_selfPath[MAX_PATH * 2];

/* ---------- 小工具 ---------- */

static void u64_to_dec(unsigned long long v, char *out /*>=24*/)
{
    char tmp[24];
    int  n = 0;
    if (v == 0) { out[0] = '0'; out[1] = 0; return; }
    while (v > 0 && n < (int)sizeof(tmp)) { tmp[n++] = (char)('0' + (int)(v % 10)); v /= 10; }
    int i = 0;
    while (n > 0) out[i++] = tmp[--n];
    out[i] = 0;
}

/* UTF-16 -> UTF-8，调用者 free() */
static char *wide_to_utf8(const wchar_t *w)
{
    if (!w) w = L"";
    int need = WideCharToMultiByte(CP_UTF8, 0, w, -1, NULL, 0, NULL, NULL);
    if (need <= 0) { char *e = (char *)malloc(1); if (e) e[0] = 0; return e; }
    char *buf = (char *)malloc((size_t)need);
    if (!buf) return NULL;
    WideCharToMultiByte(CP_UTF8, 0, w, -1, buf, need, NULL, NULL);
    return buf;
}

/* UTF-8 -> 单行转义文本，返回 malloc 的缓冲区 */
static char *escape_nl(const char *s)
{
    size_t n = strlen(s);
    char  *out = (char *)malloc(n * 2 + 1);
    if (!out) return NULL;
    size_t o = 0;
    for (size_t i = 0; i < n; i++) {
        unsigned char c = (unsigned char)s[i];
        switch (c) {
        case '\n': out[o++] = '\\'; out[o++] = 'n'; break;
        case '\r': out[o++] = '\\'; out[o++] = 'r'; break;
        case '\t': out[o++] = '\\'; out[o++] = 't'; break;
        case '\\': out[o++] = '\\'; out[o++] = '\\'; break;
        default:   out[o++] = (char)c; break;
        }
    }
    out[o] = 0;
    return out;
}

/* ---------- 日志 ---------- */

static void write_raw(const char *kind, const char *text)
{
    if (!g_fp) return;
    char tick[24];
    u64_to_dec(GetTickCount64(), tick);
    EnterCriticalSection(&g_cs);
    fprintf(g_fp, "%s\t%s\t%s\n", tick, kind, text ? text : "");
    fflush(g_fp);
    LeaveCriticalSection(&g_cs);
}

static void write_wide(const char *kind, const wchar_t *w)
{
    char *u8 = wide_to_utf8(w);
    char *esc = u8 ? escape_nl(u8) : NULL;
    write_raw(kind, esc ? esc : "<oom>");
    free(esc);
    free(u8);
}

static BOOL CALLBACK init_once_cb(PINIT_ONCE once, PVOID param, PVOID *ctx)
{
    (void)once; (void)param; (void)ctx;

    InitializeCriticalSection(&g_cs);

    DWORD n = GetEnvironmentVariableW(STUB_LOG_ENV, g_logPath, MAX_PATH * 2);
    if (n == 0 || n >= (DWORD)(MAX_PATH * 2)) g_logPath[0] = 0;

    wchar_t tmp[MAX_PATH];
    DWORD m = GetTempPathW(MAX_PATH, tmp);
    BOOL haveTemp = (m > 0 && m < (DWORD)MAX_PATH);

    if (!g_logPath[0] && haveTemp) {
        wchar_t sidecar[MAX_PATH * 2];
        if (wcslen(tmp) + wcslen(STUB_PATH_SIDECAR) + 1 < MAX_PATH * 2) {
            wcscpy(sidecar, tmp);
            wcscat(sidecar, STUB_PATH_SIDECAR);
            if (!read_sidecar(sidecar, g_logPath, MAX_PATH * 2)) g_logPath[0] = 0;
        }
    }

    if (!g_logPath[0] && haveTemp) {
        if (wcslen(tmp) + wcslen(STUB_LOG_DEFAULT) + 1 < MAX_PATH * 2) {
            wcscpy(g_logPath, tmp);
            wcscat(g_logPath, STUB_LOG_DEFAULT);
        }
    }

    HMODULE self = NULL;
    if (GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS |
                           GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                           (LPCWSTR)(void *)init_once_cb, &self)) {
        GetModuleFileNameW(self, g_selfPath, MAX_PATH * 2);
    } else {
        wcscpy(g_selfPath, L"?");
    }

    if (g_logPath[0]) g_fp = _wfopen(g_logPath, L"ab");

    if (g_fp) {
        char *dll = wide_to_utf8(g_selfPath);
        char *log  = wide_to_utf8(g_logPath);
        char tick[24];
        u64_to_dec(GetTickCount64(), tick);
        EnterCriticalSection(&g_cs);
        fprintf(g_fp, "%s\tINIT\tdll=%s pid=%lu log=%s\n",
                tick, dll ? dll : "?", (unsigned long)GetCurrentProcessId(), log ? log : "?");
        fflush(g_fp);
        LeaveCriticalSection(&g_cs);
        free(dll);
        free(log);
    }
    return TRUE;
}

static void ensure_ready(void)
{
    InitOnceExecuteOnce(&g_once, init_once_cb, NULL, NULL);
}

/* ---------- 导出：与原 DLL 的 7 个导出同名同签名 ----------
 * 返回值约定（原客户端库）：0 = 成功，非 0 = 失败。
 * testIfRunning 返回 0 是关键：模组据此判定「NVDA 在跑」并选中 NVDA 后端。
 */

__declspec(dllexport) int __stdcall nvdaController_testIfRunning(void)
{
    ensure_ready();
    write_raw("PROBE", "");
    return 0;
}

__declspec(dllexport) int __stdcall nvdaController_speakText(const wchar_t *text)
{
    ensure_ready();
    write_wide("SPEAK", text);
    return 0;
}

__declspec(dllexport) int __stdcall nvdaController_cancelSpeech(void)
{
    ensure_ready();
    write_raw("CANCEL", "");
    return 0;
}

__declspec(dllexport) int __stdcall nvdaController_speakSsml(const wchar_t *ssml,
                                                            int symbolLevel,
                                                            int priority,
                                                            int async)
{
    (void)symbolLevel; (void)priority; (void)async;
    ensure_ready();
    write_wide("SSML", ssml);
    return 0;
}

__declspec(dllexport) int __stdcall nvdaController_brailleMessage(const wchar_t *message)
{
    ensure_ready();
    write_wide("BRAILLE", message);
    return 0;
}

__declspec(dllexport) int __stdcall nvdaController_getProcessId(unsigned long *pid)
{
    ensure_ready();
    if (pid) *pid = GetCurrentProcessId();
    write_raw("GETPID", "");
    return 0;
}

typedef void (__stdcall *nvdaOnSsmlMarkReached)(const wchar_t *mark);

__declspec(dllexport) int __stdcall nvdaController_setOnSsmlMarkReachedCallback(
    nvdaOnSsmlMarkReached callback)
{
    (void)callback;
    ensure_ready();
    write_raw("SETCB", "");
    return 0;
}

BOOL WINAPI DllMain(HINSTANCE inst, DWORD reason, LPVOID reserved)
{
    (void)inst; (void)reserved;
    if (reason == DLL_PROCESS_ATTACH) {
        /* 不在这里写日志：DllMain 里做 I/O 有加载器锁风险，留到首次调用。 */
    } else if (reason == DLL_PROCESS_DETACH) {
        ensure_ready();
        if (g_fp) { fflush(g_fp); fclose(g_fp); g_fp = NULL; }
    }
    return TRUE;
}
