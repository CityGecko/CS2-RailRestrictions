// Rail Restrictions for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

import { useEffect, useState } from "react";
import { bindValue, trigger, useValue } from "cs2/api";
import { useLocalization } from "cs2/l10n";
import { Button, FloatingButton, Panel, Scrollable } from "cs2/ui";
import buttonIcon from "images/rail-button.png";
import styles from "./rail-panel.module.scss";

const GROUP = "railRestrictions";

interface Finding {
    index: number;
    text: string;
    warning: boolean;
    places: number;
    next: number;
}

interface KindColor {
    hex: string;
    opacity: number;
}

interface Colors {
    passenger: KindColor;
    cargo: KindColor;
    lineWidth: number;
    showOverlay: boolean;
    presets: string[];
}

const panelOpen$ = bindValue<boolean>(GROUP, "panelOpen", false);
const toolActive$ = bindValue<boolean>(GROUP, "toolActive", false);
const restrictedCount$ = bindValue<number>(GROUP, "restrictedCount", 0);
const findings$ = bindValue<Finding[]>(GROUP, "findings", []);
const colors$ = bindValue<Colors | null>(GROUP, "colors", null);
// "index:tick" of the finding whose map icon was clicked; the tick makes a second click count again.
const highlight$ = bindValue<string>(GROUP, "highlight", "");
// 0 = top left, 1 = the game's Universal Mods menu (setting "Button location").
const buttonLocation$ = bindValue<number>(GROUP, "buttonLocation", 0);

/** Text from the mod's translations (Translations/*.csv, registered as "RailRestrictions.KEY"); {0}, {1} ... are filled in. */
const useText = () => {
    const { translate } = useLocalization();
    return (key: string, fallback: string, ...args: (string | number)[]) => {
        let text = translate("RailRestrictions." + key, fallback) ?? fallback;
        args.forEach((arg, i) => {
            text = text.split(`{${i}}`).join(String(arg));
        });
        return text;
    };
};

export const RailButton = () => {
    const open = useValue(panelOpen$);
    return (
        <FloatingButton
            src={buttonIcon}
            tinted={false}
            selected={open}
            tooltipLabel="Rail Restrictions"
            onSelect={() => trigger(GROUP, "togglePanel")}
        />
    );
};

// Both places are always registered; each shows the button only when it is the chosen place.
// When the button sits in the Universal Mods menu, the top left place keeps an invisible copy of the icon,
// so the picture is already loaded when that menu opens (display:none might skip loading it).
export const RailButtonTopLeft = () =>
    useValue(buttonLocation$) === 0 ? (
        <RailButton />
    ) : (
        <img
            src={buttonIcon}
            style={{ position: "absolute", width: "1rem", height: "1rem", opacity: 0, pointerEvents: "none" }}
        />
    );
export const RailButtonUniversal = () => (useValue(buttonLocation$) === 1 ? <RailButton /> : null);

export const RailPanel = () => {
    const open = useValue(panelOpen$);
    if (!open) {
        return null;
    }

    return (
        <Panel
            draggable={true}
            initialPosition={{ x: 0.08, y: 0.12 }}
            className={styles.panel}
            header={<div className={styles.title}>Rail Restrictions</div>}
            onClose={() => trigger(GROUP, "togglePanel")}
        >
            <ToolSection />
            <ChecksSection />
            <ColorsSection />
            <HelpSection />
        </Panel>
    );
};

const ToolSection = () => {
    const t = useText();
    const active = useValue(toolActive$);
    const count = useValue(restrictedCount$);
    return (
        <div className={styles.section}>
            <div className={styles.row}>
                <div className={styles.label}>{t("UI_RESTRICTED_SEGMENTS", "Restricted segments: {0}", count)}</div>
                <Button variant="flat" selected={active} className={styles.button} onSelect={() => trigger(GROUP, "toggleTool")}>
                    {active ? t("UI_TOOL_ON", "Track tool: on") : t("UI_TOOL_OFF", "Track tool: off")}
                </Button>
            </div>
            <div className={styles.hint}>
                {t("UI_TOOL_HINT", "Click a track: Both - Passenger only - Cargo only. Right click leaves the tool.")}
            </div>
        </div>
    );
};

const Fold = (props: { open: boolean; title: string; onToggle: () => void }) => (
    <div className={styles.fold} onClick={props.onToggle}>
        <img className={styles.foldMark} src={props.open ? "Media/Glyphs/ThickStrokeArrowDown.svg" : "Media/Glyphs/ThickStrokeArrowRight.svg"} />
        <span className={styles.heading}>{props.title}</span>
    </div>
);

const ChecksSection = () => {
    const t = useText();
    const findings = useValue(findings$);
    // null = automatic: open while there are problems. A click decides until the window is closed.
    const [manual, setManual] = useState<boolean | null>(null);
    const open = manual ?? findings.length > 0;
    const highlight = useValue(highlight$);
    const [marked, setMarked] = useState(-1);
    useEffect(() => {
        if (!highlight) {
            return;
        }

        // Icon clicked on the map: open the list and mark that problem for a few seconds.
        const index = Number(highlight.split(":")[0]);
        setManual(true);
        setMarked(index);
        const timer = setTimeout(() => setMarked(-1), 4000);
        return () => clearTimeout(timer);
    }, [highlight]);
    return (
        <div className={styles.section}>
            <div className={styles.row}>
                <Fold open={open} title={t("UI_PROBLEMS", "Problems ({0})", findings.length)} onToggle={() => setManual(!open)} />
                <Button variant="flat" className={styles.button} onSelect={() => trigger(GROUP, "checkNow")}>
                    {t("CHECK_NOW", "Check now")}
                </Button>
            </div>
            {!open ? null : findings.length === 0 ? (
                <div className={styles.hint}>{t("UI_NO_PROBLEMS", "No problems caused by restrictions.")}</div>
            ) : (
                <Scrollable className={styles.list} vertical={true} trackVisibility="scrollable">
                    {findings.map((f) => (
                        <div key={f.index} className={f.index === marked ? `${styles.finding} ${styles.marked}` : styles.finding}>
                            <div className={f.warning ? styles.warning : styles.info}>
                                <div className={styles.mark}><span>{f.warning ? "!" : "i"}</span></div>
                                {f.warning ? t("WARNING", "Warning") : t("INFO", "Info")}
                            </div>
                            <div className={styles.findingText}>{f.text}</div>
                            <Button variant="flat" className={styles.jump} onSelect={() => trigger(GROUP, "jumpTo", f.index)}>
                                {t("JUMP_TO", "Jump to")}
                                {f.places > 1 ? ` ${(f.next % f.places) + 1}/${f.places}` : ""}
                            </Button>
                        </div>
                    ))}
                </Scrollable>
            )}
        </div>
    );
};

// Help for players (Karl 14.12.): what the tool does, what warnings and infos mean, how "Jump to" works.
const HelpSection = () => {
    const t = useText();
    const [open, setOpen] = useState(false);
    return (
        <div className={styles.section}>
            <div className={styles.row}>
                <Fold open={open} title={t("UI_HELP", "Help")} onToggle={() => setOpen(!open)} />
            </div>
            {!open ? null : (
                <Scrollable className={styles.help} vertical={true} trackVisibility="scrollable">
                    <div className={styles.helpTitle}>{t("HELP_TOOL_TITLE", "Restricting track")}</div>
                    <div className={styles.helpText}>{t("HELP_TOOL", "")}</div>
                    <div className={styles.helpTitle}>{t("HELP_PROBLEMS_TITLE", "Problems")}</div>
                    <div className={styles.helpText}>{t("HELP_PROBLEMS", "")}</div>
                    <div className={styles.helpItem}>
                        <div className={styles.warning}>
                            <div className={styles.mark}><span>!</span></div>
                            {t("WARNING", "Warning")}
                        </div>
                        <div className={styles.helpText}>{t("HELP_WARNING", "")}</div>
                    </div>
                    <div className={styles.helpItem}>
                        <div className={styles.info}>
                            <div className={styles.mark}><span>i</span></div>
                            {t("INFO", "Info")}
                        </div>
                        <div className={styles.helpText}>{t("HELP_INFO", "")}</div>
                    </div>
                    <div className={styles.helpTitle}>{t("HELP_JUMP_TITLE", "Jump to and icons")}</div>
                    <div className={styles.helpText}>{t("HELP_JUMP", "")}</div>
                    <div className={styles.helpText}>{t("HELP_FIX", "")}</div>
                    <div className={styles.helpText}>{t("HELP_LIMIT", "")}</div>
                </Scrollable>
            )}
        </div>
    );
};

const ColorsSection = () => {
    const t = useText();
    const colors = useValue(colors$);
    const [open, setOpen] = useState(false);
    if (!colors) {
        return null;
    }

    if (!open) {
        return (
            <div className={styles.section}>
                <div className={styles.row}>
                    <Fold open={false} title={t("UI_DISPLAY_COLORS", "Display & Colors")} onToggle={() => setOpen(true)} />
                </div>
            </div>
        );
    }

    return (
        <div className={styles.section}>
            <div className={styles.row}>
                <Fold open={true} title={t("UI_DISPLAY_COLORS", "Display & Colors")} onToggle={() => setOpen(false)} />
                <Button
                    variant="flat"
                    selected={colors.showOverlay}
                    className={styles.button}
                    onSelect={() => trigger(GROUP, "setShowOverlay", !colors.showOverlay)}
                >
                    {colors.showOverlay ? t("UI_OVERLAY_ON", "Overlay: on") : t("UI_OVERLAY_OFF", "Overlay: off")}
                </Button>
            </div>
            <KindColorRow kind="passenger" label={t("PASSENGER_ONLY", "Passenger only")} value={colors.passenger} presets={colors.presets} />
            <KindColorRow kind="cargo" label={t("CARGO_ONLY", "Cargo only")} value={colors.cargo} presets={colors.presets} />
            <div className={styles.row}>
                <div className={styles.label}>{t("LINE_WIDTH", "Line width")}</div>
                <Stepper
                    value={`${(colors.lineWidth / 10).toFixed(1)} m`}
                    onMinus={() => trigger(GROUP, "setLineWidth", colors.lineWidth - 5)}
                    onPlus={() => trigger(GROUP, "setLineWidth", colors.lineWidth + 5)}
                />
            </div>
        </div>
    );
};

const KindColorRow = (props: { kind: string; label: string; value: KindColor; presets: string[] }) => {
    const [hex, setHex] = useState(props.value.hex);
    const apply = (value: string) => trigger(GROUP, "setColor", props.kind, value);
    return (
        <div className={styles.kind}>
            <div className={styles.row}>
                <div className={styles.label}>
                    <span className={styles.preview} style={{ backgroundColor: props.value.hex, opacity: props.value.opacity / 100 }} />
                    {props.label}
                </div>
                <Stepper
                    value={`${props.value.opacity} %`}
                    onMinus={() => trigger(GROUP, "setOpacity", props.kind, props.value.opacity - 5)}
                    onPlus={() => trigger(GROUP, "setOpacity", props.kind, props.value.opacity + 5)}
                />
            </div>
            <div className={styles.swatches}>
                {props.presets.map((p) => (
                    <div
                        key={p}
                        className={p.toUpperCase() === props.value.hex.toUpperCase() ? styles.swatchSelected : styles.swatch}
                        style={{ backgroundColor: p }}
                        onClick={() => {
                            setHex(p);
                            apply(p);
                        }}
                    />
                ))}
                <input
                    className={styles.hex}
                    type="text"
                    value={hex}
                    maxLength={7}
                    onChange={(e) => setHex(e.target.value)}
                    onBlur={() => apply(hex)}
                    onKeyDown={(e) => {
                        if (e.key === "Enter") {
                            apply(hex);
                        }
                    }}
                />
            </div>
        </div>
    );
};

const Stepper = (props: { value: string; onMinus: () => void; onPlus: () => void }) => (
    <div className={styles.stepper}>
        <Button variant="flat" className={styles.step} onSelect={props.onMinus}>
            -
        </Button>
        <div className={styles.stepValue}>{props.value}</div>
        <Button variant="flat" className={styles.step} onSelect={props.onPlus}>
            +
        </Button>
    </div>
);
