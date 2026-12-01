#ifndef TIPPER_PTO_MOTION_H
#define TIPPER_PTO_MOTION_H

enum Direction { LOWER = -1, HOLD = 0, RAISE = 1 };

static inline void tipper_pto_step(float *position, enum Direction *direction, float dt) {
    if (*direction == RAISE) {
        *position += dt / 8.0f;
        if (*position >= 1.0f) {
            *position = 1.0f;
            *direction = HOLD;
        }
    } else if (*direction == LOWER) {
        *position -= dt / 7.0f;
        if (*position <= 0.0f) {
            *position = 0.0f;
            *direction = HOLD;
        }
    }
}

#endif
