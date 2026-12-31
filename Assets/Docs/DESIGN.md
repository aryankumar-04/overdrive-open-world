# OVERDRIVE Design System

Playful, chunky, glossy game UI over a realistic 3D garage. Inspired by the Fall Guys style, but with original art, logo and icons.

## 0. Rules for the AI agent
- Read this file before creating or changing any UI.
- Use only the tokens and components below. Do not invent new colors, fonts or button styles.
- Use the UI system the project already uses. Do not switch it without asking.
- Build each component once as a reusable prefab/template, then reuse it.
- Change visuals only. Do not break existing save, settings or input logic.
- Never copy Fall Guys characters, logo or art.
- If something is not covered here, ask first.

## 1. Principles
1. **Chunky:** big shapes, thick borders, large text.
2. **Glossy 3D:** every button has a top shine and a darker bottom edge.
3. **UI is playful, world is realistic:** do not cartoon the car or garage.
4. **One primary action** per screen, always Sunny Yellow.
5. **Keep the car visible** on the main menu.

## 2. Colors

| Token | Hex | Edge (darker) | Use |
|---|---|---|---|
| `cyan` | #2AC5F3 | #1B648E | Secondary buttons, profile panel, gear, headers |
| `pink` | #FA2492 | #AA1468 | New Game, Close, Quit, "DRIVE" |
| `yellow` | #FDB529 | #B06F23 | Primary button, slider handle |
| `green` | #3DD84A | #1B8330 | Plus buttons only |
| `navy` | #27335C | #131E3E | Panels, windows, cards |
| `ink` | #242652 | - | Outlines, drop shadows, slider track |
| `white` | #FFFFFF | - | Text, borders |

Logo only: "OVER" #72E1F9, "DRIVE" #E94BA5.

Contrast: white text on `yellow` or `cyan` must always have an `ink` outline.

## 3. Typography
Font: **Titan One** (Google Fonts, OFL license). Import it into the project and create a font asset if the UI system needs one.

All UI text is UPPERCASE, white, with an `ink` outline (2-3 px) and a 3 px drop shadow.

| Style | Size at 1920x1080 |
|---|---|
| Screen title | 56 |
| Primary and secondary button | 36 |
| Card title | 34 |
| Setting label | 28 |
| Name, XP, diamonds | 30 |
| Small text (ID, %) | 22 |

## 4. Layout
- Reference resolution: **1920x1080 (16:9)**, scaling with screen size.
- Spacing scale: 8, 16, 24, 32, 48 px.
- Side margin: 24 px. Bottom margin: 48 px.
- Anchor top items to top corners and menu buttons to bottom center.
- Test at 1280x720, 1920x1080, 2560x1440 and ultrawide.

## 5. Components
Sizes are approximate, at 1920x1080.

### 5.1 Button (base)
- Rounded rectangle, radius 20 px.
- Face: solid color with a lighter top shine.
- Border: 5 px white.
- Bottom edge: 8 px in the edge color, then a soft `ink` shadow.
- Slight slant (about 3°) on main menu buttons.
- Content: icon + label, centered, 16 px gap.

| Variant | Color | Size | Extra |
|---|---|---|---|
| Primary | `yellow` | 330x90 | Soft yellow glow |
| New | `pink` | 325x85 | - |
| Secondary | `cyan` | 315x85 | - |
| Icon (gear) | `cyan` | 72x72 | White icon |
| Close | `pink` | 72x72 | White X |
| Plus | `green` | 48x48 | White + |

### 5.2 Button states
| State | Change |
|---|---|
| Hover / keyboard focus | Scale 1.06, white glow, 0.1 s |
| Pressed | Scale 0.96, move down 4 px, shorter bottom edge |
| Disabled | 50% opacity, grey |

Add a short "pop" click sound if the project has one.

### 5.3 Top panels
- Hang from the top edge, height about 108 px.
- Right edge cut at 45° like "/".
- **Profile panel:** `cyan` with a faint zigzag pattern; avatar, name, ID.
- **Currency panel:** `navy`, both sides cut parallel; XP hexagon (gold), diamond (blue), each with a plus button.
- Gap between panels: 8 px.

### 5.4 Logo
"OVERDRIVE" on **one line**, puffy bubble letters, two colors, white outline, `ink` shadow. No box, stripes or shapes behind it. Top right, left of the gear, about 400x75, with a 32 px gap. Use one transparent PNG.

### 5.5 Window
- `navy` fill, faint zigzag, radius 32 px, 6 px white border.
- Header bar in `cyan`, centered title.
- Close button at the top right.
- Background behind it: blurred and darkened by about 40%.
- Open animation: scale 0.9 to 1.0 in 0.2 s with a small bounce.

### 5.6 Card
`navy` edge color (#131E3E), radius 24 px, 24 px padding. Icon and title on the left, controls on the right.

### 5.7 Slider
- Track: 24 px high, fully rounded, `ink`.
- Fill: gradient `cyan` to `pink`.
- Handle: 48 px `yellow` circle, 5 px white border.
- Percentage on the right.
- **Stepped version:** 3 snap points with labels under them.

### 5.8 Selector
Round `cyan` arrow buttons (56 px) on both sides of the value, inside an `ink` pill.

## 6. Screens

### 6.1 Main menu
- Background: realistic garage, red Audi RS6 Avant in the center.
- Car: mouse drag rotates it 360° horizontally only. Camera height and tilt stay fixed. Dragging over UI must not rotate it. No ring or hint text.
- Top left: profile panel, then currency panel.
- Top right: logo, then gear (opens Settings).
- Bottom center, left to right: **Controls** (secondary), **New Game** (new), **Continue** (primary).
- No Quit button here.

### 6.2 Settings
Top bar stays. Main menu buttons are hidden. One large window fills the space below the top bar, with no scrolling.

| Card | Control |
|---|---|
| Graphics | Stepped slider: Low, Medium, High |
| Audio | Sliders: Master, Engine, Ambient volume |
| Gameplay | Selector: Time of Day |

- Bottom of window: **Reset** (primary) and **Quit Game** (new, power icon).
- Reset and Quit Game open a confirm popup first.
- Changes apply and save automatically.
- Esc or X closes the window.
- No road surface, language, or touch/tilt options.

## 7. New screens (including Controls)
1. Use the Window component with a Close button.
2. Group content in Cards.
3. Use one primary button at most.
4. For Controls, show each key as a white rounded keycap with `ink` text, next to its action.

## 8. Done checklist
- [ ] Only listed colors and Titan One used
- [ ] All buttons have hover, focus and pressed states
- [ ] Works with mouse and keyboard
- [ ] Nothing overlaps at any tested resolution
- [ ] Car is not covered on the main menu
