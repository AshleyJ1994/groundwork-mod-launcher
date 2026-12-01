#ifndef TIPPER_PTO_PANEL_H
#define TIPPER_PTO_PANEL_H

#include <windows.h>

enum PtoPayloadUnit { PTO_PAYLOAD_UNAVAILABLE, PTO_PAYLOAD_KG, PTO_PAYLOAD_CUBIC_METRES };

typedef struct {
    unsigned angle_tenths, air_tenths, oil_bar, oil_celsius;
    int direction;
    BOOL pto;
    enum PtoPayloadUnit payload_unit;
    float payload;
    BOOL cargo_only;
} PtoReading;

enum PtoCorner { TOP_LEFT, TOP_RIGHT, BOTTOM_LEFT, BOTTOM_RIGHT };
typedef struct {
    enum PtoCorner corner;
    int scale, offset_x, offset_y;
    BOOL compact;
} PtoPanelSettings;
enum PtoAction { TOGGLE_PTO, START_RAISE, SELECT_HOLD, START_LOWER, TOGGLE_PANEL, ACTION_COUNT };
typedef struct { wchar_t key[ACTION_COUNT][24]; } PtoBindings;

BOOL pto_panel_attachment_is_current(void);
BOOL pto_panel_loading_is_current(void);

void pto_panel_update(HWND owner, const PtoReading *reading, BOOL visible,
                      const PtoPanelSettings *settings, const PtoBindings *bindings);

#endif
