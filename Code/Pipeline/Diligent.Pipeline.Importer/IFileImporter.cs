using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Reflection;

namespace Diligent.Pipeline.Importer;

/// Turns one OS file into a source under the project's sources tree plus the typed asset instances
/// that point at it.
///
/// Implementations live with their asset modules and the executable registers them; routing is by
/// lowercase extension. Several importers may claim one extension, and the registry exposes every
/// match so a caller can offer a chooser.
public interface IFileImporter
{
    /// Shown in menus and choosers.
    string Label { get; }

    /// Whether the slow half of this import can run OFF the interface thread.
    ///
    /// A slow importer splits in two: PrepareOnWorker does the pure parse and decode of the source
    /// file, touching no project and no database, and its payload is then handed to Import on the
    /// main thread for the fast database fan out.
    bool WantsWorkerPrepare => false;

    /// Whether an import makes a group of its own, named after the file, in the group it is given
    /// (a model's folder), so a reimport goes into that group's parent. Default: no.
    bool ImportsIntoItsOwnGroup => false;

    /// Whether the files it imports are code (scripts, their project files), which live in the
    /// project's Code/ folder: a new one found there is imported where it lies. Default: no.
    bool ImportsCode => false;

    /// Does this importer claim the extension? Lowercase, and without the dot.
    bool Accepts(string extension);

    /// Fresh options for one import, with their defaults set, or NULL when this importer has none
    /// and the import should run immediately on the drop with no dialog.
    ImportOptions? CreateOptions() => null;

    /// The worker half, whose payload is handed straight to Import.
    object? PrepareOnWorker(string sourcePath) => null;

    /// Everything Import would create, WITHOUT touching the project or the database, which is what
    /// the review dialog renders.
    ///
    /// `prepared` is the worker payload when the two phase path ran, and an importer that supports
    /// both should reuse it rather than parse the file again. Leaving the plan empty means no per
    /// resource review.
    void DescribeImport(string sourcePath, ImportOptions? options, object? prepared,
        ImportPlan outPlan)
    {
    }

    /// What one of the options' settings will do to this file ("Cuts 0.19 s from the end"), in
    /// `outEffect`, or why it cannot apply to it ("It is mono already"), in `outReason`, which
    /// shows the setting disabled. `prepared` is PrepareOnWorker's payload when the two phase path
    /// ran (null: nothing read, nothing to say). Default: nothing to say.
    void DescribeSetting(string sourcePath, ImportOptions? options, object? prepared,
        FieldAccessor setting, out string outEffect, out string outReason)
    {
        outEffect = string.Empty;
        outReason = string.Empty;
    }

    /// A part's own settings (a clip's root motion), a reflected object the import window shows in
    /// the part's details and the import applies to that part (ImportOptions.SelectionSettings);
    /// null when parts of its kind have none. It starts as the part would import: its asset's own,
    /// when `group` (the group the file imports into) has it from an earlier import, else the
    /// file's settings' default.
    object? PartSettings(string sourcePath, ImportOptions? options, ImportPlanEntry part,
        Group? group) => null;

    /// Whether `setting` (a field's name) of this importer's options is only the default for a
    /// setting each part carries (PartSettings): the import window shows it on the parts, not among
    /// the file's.
    bool SettingIsPerPart(string setting) => false;

    /// The bool setting of this importer's options (its field's name) that, off, leaves every part
    /// of `kind` out of the import (a model's ImportTextures for its textures); empty when none
    /// does. The import window makes a kind's row in its tree that setting, and hides it among the
    /// settings.
    string KindSetting(ImportResourceKind kind) => string.Empty;

    /// What part `part` (an entry of this file's plan) holds, as the file has it, a fact each,
    /// appended to `outFacts` (the caller's): a material's colour and roughness, a mesh's
    /// triangles. Read only: changing them is the asset's page after import. `prepared` is
    /// PrepareOnWorker's payload when the two phase path ran; without it an importer that would
    /// have to read the file again says nothing. Default: nothing.
    void DescribePart(string sourcePath, ImportOptions? options, object? prepared,
        ImportPlanEntry part, List<ImportPartFact> outFacts)
    {
    }

    /// `setting` of `options` was just changed (in the import window, or by an agent): the importer
    /// may change the settings that follow from it, as a texture's colour space follows its usage.
    /// Default: none follow.
    void SettingChanged(ImportOptions options, FieldAccessor setting)
    {
    }

    /// Sets `options` (CreateOptions') as this importer would choose them for the file at
    /// `sourcePath`, before anyone sees them: a texture's usage guessed from its name, say. Reads
    /// at most a file's header. Default: the options' own defaults stand.
    void InitializeOptions(string sourcePath, ImportOptions options)
    {
    }

    /// The asset type a SINGLE-ASSET importer makes of `sourcePath`, for the name clash check
    /// before an import; empty for an importer that makes several (a model's), which keeps its own
    /// names apart.
    string AssetTypeName(string sourcePath) => string.Empty;

    /// The asset type that stands for `sourcePath` where the file is listed (its icon in the import
    /// window): the one asset a single-asset importer makes, else the one the others hang from (a
    /// model's manifest).
    string ListedTypeName(string sourcePath) => AssetTypeName(sourcePath);

    /// The clash an import of `sourcePath` would meet in `group` under the names `plan` gives
    /// (null: the file's own): what the editor's window shows on the file's row, and what an agent's
    /// import is refused with. Default: a single asset (AssetTypeName) under its Asset entry's
    /// target, else the file's stem; none when AssetTypeName is empty. An importer that makes
    /// several says what it claims (a model, its folder).
    void FindClash(Group? group, string sourcePath, ImportPlan? plan, string ledgerPath,
        ImportClash outClash)
    {
        ArgumentNullException.ThrowIfNull(outClash);

        outClash.Clear();
        string typeName = AssetTypeName(sourcePath);
        if (typeName.Length != 0)
        {
            ImportPaths.SingleAssetClash(group, sourcePath, typeName, plan, ledgerPath, outClash);
        }
    }

    /// Re-import memory: the selection a PREVIOUS import of this source stored in the target group,
    /// left empty when there is none or the importer does not support it.
    ///
    /// The caller merges it onto the fresh plan, so re-importing does not re-ask decisions that
    /// were already settled.
    void StoredSelection(Group? group, string sourcePath, ImportPlan outPlan)
    {
    }

    /// Imports the file at an absolute path: copies the source under the sources tree and creates
    /// the typed asset instances in the group. Returns the PRIMARY instance created, which the
    /// database owns.
    ///
    /// `options` is what CreateOptions returned after the user edited it, or null when this importer
    /// has none or the import is headless. `prepared` is the worker payload when the two phase path
    /// ran.
    ///
    /// `deferredWrites`, when given, is where the importer MAY park its bulk writes instead of
    /// writing inline, for the caller to flush on a worker. Null means everything writes inline,
    /// which is what a headless run and a test want.
    Result<Instance> Import(string sourcePath, ImportContext context, Group group,
        ImportOptions? options, object? prepared, List<DeferredImportWrite>? deferredWrites);
}
