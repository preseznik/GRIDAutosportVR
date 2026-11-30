// The in-game seat panel's picture, GRID2VR's layout (src/seat_panel.cpp there): a 768x1024
// premultiplied BGRA image with the title, the car, a side view of the seat with red arrows
// (UP / DOWN / BACK / FORWARD, or LEFT / RIGHT while Shift is held), the offsets and the keys. Its
// HUD page (H) shows the HUD as a frame with the same arrows (CLOSER / FURTHER), its placement and keys.
// xr_bridge uploads it to the panel's OpenXR quad whenever SeatPanelState.version changes.
#include <windows.h>
#include <algorithm>
#include <cwchar>
#include <memory>
#include <objidl.h>
namespace Gdiplus { using std::min; using std::max; }
#include <gdiplus.h>
#include "bridge_api.h"
#pragma comment(lib, "gdiplus.lib")

namespace {
ULONG_PTR gdiplusToken;
bool gdiplusReady;

// A short name for a Windows virtual-key code.
void keyName(UINT vk, wchar_t (&out)[32]) {
    switch (vk) {
    case VK_TAB: wcscpy_s(out, L"Tab"); return;
    case VK_UP: wcscpy_s(out, L"Up"); return;
    case VK_DOWN: wcscpy_s(out, L"Down"); return;
    case VK_LEFT: wcscpy_s(out, L"Left"); return;
    case VK_RIGHT: wcscpy_s(out, L"Right"); return;
    case VK_PRIOR: wcscpy_s(out, L"Page Up"); return;
    case VK_NEXT: wcscpy_s(out, L"Page Down"); return;
    case VK_HOME: wcscpy_s(out, L"Home"); return;
    case VK_END: wcscpy_s(out, L"End"); return;
    case VK_INSERT: wcscpy_s(out, L"Insert"); return;
    case VK_DELETE: wcscpy_s(out, L"Delete"); return;
    case VK_SPACE: wcscpy_s(out, L"Space"); return;
    default: break;
    }
    if (vk >= VK_NUMPAD0 && vk <= VK_NUMPAD9) { swprintf_s(out, L"Num %u", vk - VK_NUMPAD0); return; }
    if (vk >= VK_F1 && vk <= VK_F24) { swprintf_s(out, L"F%u", vk - VK_F1 + 1); return; }
    const UINT scan = MapVirtualKeyW(vk, MAPVK_VK_TO_VSC);
    if (scan && GetKeyNameTextW(LONG(scan << 16), out, 32) > 0) return;
    swprintf_s(out, L"Key %u", vk);
}

// Whole centimetres as GRID2VR shows them; half centimetres (from the launcher) with one decimal.
void centimetres(int millimetres, wchar_t (&out)[16]) {
    if (millimetres % 10 == 0) swprintf_s(out, L"%+d cm", millimetres / 10);
    else swprintf_s(out, L"%+.1f cm", millimetres / 10.0);
}
// A controller mask's buttons (XINPUT_GAMEPAD, 0x10000 / 0x20000 the triggers), or a dash for none.
void padName(unsigned long mask, wchar_t (&out)[40]) {
    static const struct { unsigned long bit; const wchar_t* name; } buttons[] = {
        {0x0001, L"D-pad \x2191"}, {0x0002, L"D-pad \x2193"}, {0x0004, L"D-pad \x2190"}, {0x0008, L"D-pad \x2192"},
        {0x0010, L"Menu"}, {0x0020, L"View"}, {0x0040, L"L-stick"}, {0x0080, L"R-stick"}, {0x0100, L"LB"}, {0x0200, L"RB"},
        {0x1000, L"A"}, {0x2000, L"B"}, {0x4000, L"X"}, {0x8000, L"Y"}, {0x10000, L"LT"}, {0x20000, L"RT"}};
    out[0] = 0;
    for (const auto& b : buttons) {
        if (!(mask & b.bit)) continue;
        if (out[0]) wcscat_s(out, L"+");
        wcscat_s(out, b.name);
    }
    if (!out[0]) wcscpy_s(out, L"\x2013");
}
} // namespace

bool AutosportPaintSeatPanel(const SeatPanelState& state, BYTE* pixels, UINT width, UINT height) {
    using namespace Gdiplus;
    if (!gdiplusReady) {
        GdiplusStartupInput startup;
        if (GdiplusStartup(&gdiplusToken, &startup, nullptr) != Ok) return false;
        gdiplusReady = true;
    }
    Bitmap bitmap(INT(width), INT(height), INT(width * 4), PixelFormat32bppPARGB, pixels);
    if (bitmap.GetLastStatus() != Ok) return false;
    Graphics g(&bitmap);
    // Drawn in GRID2VR's 768x1024 coordinates, scaled to the panel's size.
    g.ScaleTransform(width / 768.f, height / 1024.f);
    g.SetSmoothingMode(SmoothingModeAntiAlias);
    g.SetTextRenderingHint(TextRenderingHintAntiAliasGridFit);
    g.Clear(Color(238, 25, 27, 29));
    const Color redAccent(255, 255, 119, 115); // GRID2VR's dark-theme accent (#ff7773).
    SolidBrush white(Color(255, 245, 245, 245)), accent(redAccent);
    Font title(L"Segoe UI", 43, FontStyleBold, UnitPixel), normal(L"Segoe UI", 29, FontStyleRegular, UnitPixel),
         bold(L"Segoe UI", 32, FontStyleBold, UnitPixel);
    auto label = [&](const wchar_t* text, float x, float y, float w, float h, Font& font, Brush& brush) {
        g.DrawString(text, -1, &font, RectF(x, y, w, h), nullptr, &brush);
    };
    // Keyboard keys and controller buttons per action (PanelAction), as the bottom lines show them.
    wchar_t key[PanelKeyCount][32];
    for (int i = 0; i < PanelKeyCount; ++i) {
        if (state.keys[i]) keyName(state.keys[i], key[i]);
        else wcscpy_s(key[i], L"\x2013");
    }
    wchar_t pad[PanelActionCount][40];
    for (int i = 0; i < PanelActionCount; ++i) padName(state.pad[i], pad[i]);
    wchar_t line[256];
    auto arrow = [&](float x, float y, float dx, float dy) {
        Pen pen(redAccent, 9);
        g.DrawLine(&pen, x - dx * 23, y - dy * 23, x + dx * 23, y + dy * 23);
        const PointF triangle[] = {{x + dx * 40, y + dy * 40}, {x + dx * 12 - dy * 20, y + dy * 12 + dx * 20},
                                   {x + dx * 12 + dy * 20, y + dy * 12 - dx * 20}};
        g.FillPolygon(&accent, triangle, 3);
    };
    const bool hud = state.hudPage;
    const bool controller = state.padSeen;
    label(hud ? L"HUD POSITION" : L"SEAT POSITION", 40, 30, 690, 65, title, white);
    label(hud ? L"For every car" : state.name, 40, 98, 690, 80, normal, white);
    if (controller && state.pad[PanelSave]) swprintf_s(line, L"%s or %s: save & close", key[PanelOpen], pad[PanelSave]);
    else swprintf_s(line, L"%s: save & close", key[PanelOpen]);
    label(line, 40, 174, 690, 45, normal, accent);
    if (hud) {
        // The HUD as a frame with a dial in its corner.
        Pen framePen(Color(255, 245, 245, 245), 10);
        g.DrawRectangle(&framePen, 270.f, 350.f, 228.f, 128.f);
        g.DrawEllipse(&framePen, 430.f, 410.f, 52.f, 52.f);
    } else {
        // The seat from the side, facing right (the car's front).
        Pen seatPen(Color(255, 245, 245, 245), 24);
        seatPen.SetLineJoin(LineJoinRound); seatPen.SetStartCap(LineCapRound); seatPen.SetEndCap(LineCapRound);
        const PointF seatPoints[] = {{330, 315}, {347, 426}, {364, 480}, {445, 480}, {480, 520}};
        g.DrawLines(&seatPen, seatPoints, 5);
    }
    arrow(384, 254, 0, -1); arrow(384, 555, 0, 1); arrow(126, 406, -1, 0); arrow(642, 406, 1, 0);
    label(L"UP", 356, 286, 90, 45, bold, white);
    label(L"DOWN", 335, 597, 130, 45, bold, white);
    label(state.sideways ? L"LEFT" : hud ? L"CLOSER" : L"BACK", 55, 451, 180, 45, bold, white);
    label(state.sideways ? L"RIGHT" : hud ? L"FURTHER" : L"FORWARD", 550, 451, 205, 45, bold, white);
    wchar_t h[16], d[16], s[16];
    if (hud) {
        centimetres(state.hud.up * 10, h); centimetres(state.hud.right * 10, s);
        swprintf_s(line, L"Distance   %.2f m\nSize         %d%%\nHeight      %s\nSideways   %s", state.hud.distance / 100.0, state.hud.size, h, s);
        label(line, 175, 644, 550, 176, bold, white);
    } else {
        centimetres(state.up, h); centimetres(state.forward, d); centimetres(state.right, s);
        swprintf_s(line, L"Height      %s\nDepth       %s\nSideways   %s", h, d, s);
        label(line, 175, 668, 550, 145, bold, white);
    }
    // The keys and buttons, small: keyboard, then controller (once one is seen), then the wheel.
    Font fine(L"Segoe UI", 26, FontStyleRegular, UnitPixel);
    const wchar_t* depth = hud ? L"distance" : L"depth";
    float y = 822;
    auto row = [&](const wchar_t* text) { label(text, 40, y, 700, 36, fine, white); y += 34; };
    swprintf_s(line, L"%s / %s height \x00b7 %s / %s %s \x00b7 Shift: sideways", key[PanelUp], key[PanelDown], key[PanelBack], key[PanelForward], depth);
    row(line);
    if (hud) swprintf_s(line, L"%s / %s size \x00b7 Enter save \x00b7 Esc cancel \x00b7 %s seat", key[PanelSmaller], key[PanelLarger], key[PanelPage]);
    else if (state.hudFixed) swprintf_s(line, L"Enter save \x00b7 Esc cancel \x00b7 Backspace reset \x00b7 %s HUD", key[PanelPage]);
    else swprintf_s(line, L"Enter save \x00b7 Esc cancel \x00b7 Backspace reset");
    row(line);
    if (controller) {
        // Two buttons for one move: "D-pad ↑ / ↓" when both are on the D-pad.
        auto pair = [&](int a, int b, wchar_t (&out)[96]) {
            const bool dpad = !wcsncmp(pad[a], L"D-pad ", 6) && !wcsncmp(pad[b], L"D-pad ", 6) && !wcschr(pad[a], L'+') && !wcschr(pad[b], L'+');
            if (dpad) swprintf_s(out, L"D-pad %s / %s", pad[a] + 6, pad[b] + 6);
            else swprintf_s(out, L"%s / %s", pad[a], pad[b]);
        };
        wchar_t vertical[96], depthPair[96], side[96], size[96];
        pair(PanelUp, PanelDown, vertical); pair(PanelBack, PanelForward, depthPair); pair(PanelLeft, PanelRight, side);
        pair(PanelSmaller, PanelLarger, size);
        y += 6;
        swprintf_s(line, L"%s height \x00b7 %s %s", vertical, depthPair, depth);
        row(line);
        if (hud) swprintf_s(line, L"%s sideways \x00b7 %s size", side, size);
        else swprintf_s(line, L"%s sideways \x00b7 %s save \x00b7 %s cancel", side, pad[PanelSave], pad[PanelCancel]);
        row(line);
        if (hud) swprintf_s(line, L"%s save \x00b7 %s cancel \x00b7 %s reset \x00b7 %s seat", pad[PanelSave], pad[PanelCancel], pad[PanelReset], pad[PanelPage]);
        else if (state.hudFixed) swprintf_s(line, L"%s reset \x00b7 %s HUD", pad[PanelReset], pad[PanelPage]);
        else swprintf_s(line, L"%s reset", pad[PanelReset]);
        row(line);
    }
    if (state.wheel && y < 990) row(L"Wheel: the buttons set in the launcher");
    return g.GetLastStatus() == Ok;
}
