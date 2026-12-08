# HW Widget design

## Brief

- **Who:** anyone who wants their PC's load and heat on the taskbar: developers, gamers, people on a hot laptop.
- **When:** at a glance while working, many times a day; and when the fan spins up or the machine feels slow.
- **Decision it helps make:** is this PC busy or hot, and which program is causing it?
- **Next action:** close or pause the busy program, open "Show all programs", or let the machine cool down.
- **Evidence they need:** temperature, CPU, memory, GPU, disk and network now; the programs behind each; the last 24 hours.

Hardest screen: the details card on a 14" laptop (1536×960 DIP monitor, 1536×872 work area) with 2 GPUs, several drives and adapters.
Then: the pill (normal, warm, hot, unknown), the "Show all programs" window, the alerts.

## Direction: "Solarity widget family"

The pill and card follow the Solarity taskbar widgets (CI Widget, Machines Widget, AI usage widgets): a dark or light
capsule on the taskbar or the shared widget strip, and a card that opens on a click (never on hover) and closes on the next click.

- The pill is a **row of metric cells**: temperature, CPU, RAM, then GPU or disk, then network. Each cell has its label,
  value and a thin bar. Warm values turn amber, critical values turn amber-to-red, so state never relies on colour alone.
- **Card size (Windows):** the whole work area of the pill's monitor (the taskbar and the pill stay visible for the click
  that closes it): 1536 × 872 DIP on the 14" laptop, 2560 × 1352 on the 27" Dell, for short and long content alike. Its
  text, rows and spacing are drawn 1.1× larger (`CardZoom`): it lays out on the work area divided by 1.1 (793 DIP tall
  on the laptop, was 768 at 80%), so it reads more easily and still shows more than the 80% card. The size is recomputed for the monitor and DPI the card opens on, and the card is kept on screen. GNOME and
  macOS keep their own card sizes.
- **Spare height:** the chart's frame grows into its column's spare height (under the meters on the left, or under both
  columns), the snooze line and footer sit at the card's bottom, and what is still left stays at the bottom of a
  column, never between the header and the content. Content that does not fit after every fitting step is clipped at
  the footer, never drawn past the card's edge.
- **2 columns from 760 DIP wide** (the 14" laptop included):
  - Left: the live meters, the per-core CPU bars, each drive's used space and busy time, and each adapter's speeds,
    then the chart when that leaves the least blank space. The card is the whole work area tall and the chart grows
    into what is left, so it goes under the meters, under the lists or under both columns, whichever leaves the
    shortest blank at a column's bottom (`PlaceChart`).
  - Right: the top-5 lists. Each has a heading that says what it ranks: "CPU · top programs", "Temperature · hottest
    sensors", "Network · programs by open connections". From a 900 DIP right column (the 2560 monitor) the lists sit
    in 2 sub-columns, each list in the shorter one, so a name and its number are never 1,000 DIP apart. Each line has a
    soft rounded tint behind it, clear of the text: its share of the list's biggest number.
- **1 column below 760 DIP:** each meter has its list beside it; with no lists the meters span the card.
- **Fitting the height:** when the content would pass the card's height, it gives up detail in this order:
  1. the chart's frame shrinks from 132 to 90 DIP (never lower);
  2. the card turns compact (meters 50, list lines 18 at 14 px, the per-core bars a 1-row strip, drives and adapters
     1 line each) and the chart moves under the left column's meters;
  3. the GPUs' lists merge into 1 ("GPU · top programs, all GPUs", each program at its busiest GPU);
  4. the drives and adapters, then the per-core strip, are dropped;
  5. only then do lists go under 5 lines, and last the chart goes.

  When the lists were what did not fit, the per-core strip, then the drives and adapters, come back if they fit.
  On the laptop the busiest content (6 lists) shows 4 lines a list, as before (5 need a 797 DIP card, the card is 768),
  now with the per-core strip, drives and adapters kept; lighter content shows 5. Compact, the chart beside the
  meters. On the 27" Dell every list shows 5 with everything, roomy.
- **Honest labels:** Windows has no per-program network bytes without admin rights. The Network list therefore ranks
  programs by open connections and says so. The Disk list counts data read, which includes network downloads, and says so.
- **Last 24 hours** (the card's bottom, full width, or under the left column on a short card): CPU, RAM, GPU and temperature (°C) on 1 shared 0–100 scale. It uses
  the family's chart style: dotted gridlines at 25/50/75%, hours along the bottom, and peaks below. The plot sits on a
  dark inset (darker than the card in the dark theme), and hours with no reading get a hatched band labelled
  "no data" on a card-coloured chip.
- **Alerts** are Windows notifications. While snoozed, the card has 1 line above the footer, e.g. "Alerts snoozed until
  tomorrow 08:00".

## Tokens

Colours live in `windows/src/Render.cs` (`Palette`, `Painter`), `linux/.../model.js` (`COLORS`) and
`macos/Sources/Core.swift` (`Colors`).

| Role | Dark | Light |
| --- | --- | --- |
| Background (pill) | #2A2A40 → #18182A | #FFFFFF → #EEF1F8 |
| Background (card) | #26263B → #15151F | #FFFFFF → #F3F5FB |
| Text / sub text | #F8FAFC / #A5ABC3 | #111827 / #5B6478 |
| Warm (amber) | #FCD34D | #92400E |
| Critical (red) | #FCA5A5 | #B91C1C |
| Pinned | #A78BFA | #6D28D9 |

| Metric | Bar gradient | Label tint |
| --- | --- | --- |
| CPU | #38BDF8 → #3B82F6 (sky to blue) | light: darkened by half |
| Memory | #2DD4BF → #14B8A6 (teal) | light: darkened by half |
| GPU | #A3E635 → #4ADE80 (lime to green) | light: darkened by half |
| Disk | #FBBF24 → #F97316 (amber to orange) | light: darkened by half |
| Network | #A5B4FC → #818CF8 (1 indigo hue) | light: darkened by half |
| Heat (warm / critical) | → #F59E0B / #F59E0B → #EF4444 | |
| Temperature ramp | #22D3EE · #34D399 · #A3E635 · #FACC15 · #FB923C · #EF4444 at 35/50/65/75/85/95 °C | |

- **Card border:** a rainbow of #22D3EE, #38BDF8, #2DD4BF, #34D399, #A3E635, #FACC15, #FB923C. The logo dot is
  #22D3EE → #34D399.
- **Never** use pink, magenta, fuchsia or rose (#F472B6, #F43F5E and the like), and never a purple-to-blue gradient.
  The self-test checks every accent's hue.
- **Contrast:** every text colour reaches 4.5:1 on its backgrounds in both themes. The self-test checks the light tints,
  list headings, warm, critical and Pinned.
- **Type (Segoe UI, sizes in DIP pixels):**
  - card title 20 px bold (15 pt);
  - section titles, list headings and values 16–20 px bold;
  - body text, list lines and chart labels 15 px (11.25 pt); compact list lines, drives and adapters 14 px (10.5 pt).

  The fonts are made once and kept.
- **Spacing:** card padding 20, column gap 32, section gap 12 (compact 6), list line 21 (18), meter 60 (50).
- **Radius tiers:** pill = full capsule, card 16, chart frame 8, bars = full.
- **Elevation:** only the card has a shadow (the family's soft stacked shadow).
- **Motion:** none.

## Do and don't

- Do say what each number is and its unit ("402 of 476 GB used · 4% busy", "48 connections").
- Do say when a value is unknown and why ("No CPU sensor readable without admin").
- Don't add keyboard shortcuts, modes or settings nobody asked for.
- Don't claim per-program network bytes: only connection counts are readable without admin rights.

## Taste

- Owner: the details card must be big enough to read (the whole screen since 2026-12-07, 10% larger text; 80% from 2026-11-29; half before), with the top programs in every list: 5 lines where the card has room (a 1440 px tall screen), 4 on a laptop-sized screen (960 DIP), where 5 would need a 797 DIP card and the zoomed full-screen card is 793.
- Owner: no pink or magenta anywhere.
- Owner: the card must open and close in under 1 s.
