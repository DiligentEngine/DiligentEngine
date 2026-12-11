using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Models;

namespace Diligent.ModelImporter;

/// Loading a model file and cooking it in one call.
///
/// The convenience over doing both by hand, and the seam an application or an editor drives. It
/// keeps the loader dependency INSIDE this library: a caller wanting a cooked model does not have
/// to know which formats exist or how to register them.
public static class ModelLoadAndCook
{
    /// Loads a model file and cooks it, returning the manifest's identity.
    ///
    /// A load failure skips the cook entirely, so a file that did not parse never produces half a
    /// model in the database.
    public static Result<Guid, ModelLoadResult> LoadAndCook(string path, ContentDatabase outDb,
        string namePrefix)
    {
        Models.Model model = new Models.Model();
        ModelLoadResult loaded = ModelFileLoad.Load(path, model);
        if (loaded != ModelLoadResult.Ok)
        {
            return Result<Guid, ModelLoadResult>.Fail(loaded);
        }

        Result<Guid> cooked = ModelCook.Cook(model, outDb, namePrefix);
        if (cooked.IsOk)
        {
            return Result<Guid, ModelLoadResult>.Ok(cooked.Value);
        }

        return Result<Guid, ModelLoadResult>.Fail(ModelLoadResult.InvalidData);
    }
}
