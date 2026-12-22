// Rail Restrictions for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

import { ModRegistrar } from "cs2/modding";
import { RailButtonTopLeft, RailButtonUniversal, RailPanel } from "mods/rail-panel";

const register: ModRegistrar = (moduleRegistry) => {
    moduleRegistry.append("GameTopLeft", RailButtonTopLeft);
    moduleRegistry.append("UniversalModMenu", RailButtonUniversal);
    moduleRegistry.append("Game", RailPanel);
};

export default register;
