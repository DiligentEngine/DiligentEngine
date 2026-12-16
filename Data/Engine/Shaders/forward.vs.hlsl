// SPDX-License-Identifier: MIT
// Copyright (c) 2026-Present Robert Campbell

// variants: SKINNED INSTANCED WIND NO_MOTION MATERIAL_TABLE
// The library is shared with stages that have no material table, so it asks for the index by a name
// of its own rather than by the variant.
#ifdef MATERIAL_TABLE
#define FORWARD_MATERIAL_INDEX
#endif
#include "forward_vs.hlsli"
