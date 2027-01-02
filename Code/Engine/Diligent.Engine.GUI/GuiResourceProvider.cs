namespace Diligent.Engine.GUI;

using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.GUI;
using Diligent.Imaging;
using Diligent.GUI.Resources;
using Diligent.Resource;
using Diligent.RHI;
using Diligent.Sprites;
using Diligent.Sprites.Resource;
using Diligent.Textures.Resource;
using Diligent.VG.Resource;
using Diligent.VG.SVG;

/// The GUI's resources by asset guid ("{guid}" or the bare guid), as every other reference in the
/// engine, through the application's resource manager: a document's markup and a sheet's CSS from
/// their cooked products, an SVG from a vector image, an image from a texture (a render texture a
/// camera draws into among them). The markup, the sheets and the gamekit need no change: they ask
/// by string, as they do in the sandbox.
///
/// A guid is bound only as what it was cooked as: a handle bound as another product caches its
/// failure, and the manager keeps one handle per guid.
public sealed class GuiResourceProvider : ResourceProvider, IDisposable
{
    private readonly List<Text> m_texts = [];
    private readonly List<Picture> m_pictures = [];
    private readonly List<TextureImage> m_images = [];
    private readonly List<Atlas> m_atlases = [];

    /// Keys no texture backs now, kept for the views that may hold them.
    private readonly List<ImageDataRef> m_retired = [];

    /// Pictures replaced, kept for the widgets that may hold them.
    private readonly List<SVGDocument> m_retiredPictures = [];

    /// BORROWED; null between projects, which resolves nothing.
    private ResourceManager? m_resources;

    /// A texture an image asked for has arrived (TakeImagesArrived).
    private bool m_imagesArrived;

    /// Null tells no one.
    private TextureSink? m_sink;

    /// Told when an image key starts or stops standing for a texture (`view` invalid: it stops):
    /// the renderers that draw the GUI. The key and the view are borrowed.
    public delegate void TextureSink(ImageData key, TextureViewHandle view);

    /// The guid `path` names ("{guid}" or bare); false when it names none.
    public static bool ParseGuid(ReadOnlySpan<char> path, out Guid id)
    {
        ReadOnlySpan<char> text = path;
        if ((text.Length == 38) && (text[0] == '{') && (text[37] == '}'))
        {
            text = text.Slice(1, 36);
        }

        id = default;
        if (!Guid.TryParse(text, out id))
        {
            return false;
        }

        return id != Guid.Empty;
    }

    /// Where the guids resolve; null (between projects) resolves nothing. Another manager lets go
    /// of what was bound: an image key stays valid for what holds it and stops showing. Borrowed.
    public void SetResourceManager(ResourceManager? resources)
    {
        if (ReferenceEquals(resources, m_resources))
        {
            return;
        }

        m_resources = resources;
        foreach (TextureImage entry in m_images)
        {
            if (entry.Key != null)
            {
                Tell(entry.Key, TextureViewHandle.Invalid);
                m_retired.Add(entry.Key);
                entry.Key = null;
            }
        }

        foreach (Picture entry in m_pictures)
        {
            if (entry.Document != null)
            {
                m_retiredPictures.Add(entry.Document);
                entry.Document = null;
            }
        }

        ForgetAll();
    }

    public ResourceManager? GetResourceManager() => m_resources;

    /// The renderers' sink (null: none); told at once of every key that stands for a texture now.
    public void SetTextureSink(TextureSink? sink)
    {
        m_sink = sink;
        foreach (TextureImage entry in m_images)
        {
            if ((entry.Key != null) && (entry.Uid != 0))
            {
                Texture? texture = entry.Texture.Get;
                Tell(entry.Key, (texture != null) ? texture.View : TextureViewHandle.Invalid);
            }
        }
    }

    /// A texture's image: one key per texture, its natural size the texture's. Borrowed, kept for
    /// the provider's life.
    public override ImageData? LoadImage(ReadOnlySpan<char> path)
    {
        if (!ParseGuid(path, out Guid id))
        {
            return null;
        }

        TextureImage? entry = null;
        foreach (TextureImage known in m_images)
        {
            if (known.Id == id)
            {
                entry = known;
            }
        }

        if (entry == null)
        {
            Instance? instance = InstanceOf(id);

            // Not a texture. The texture records are several cooked types, so what is refused is
            // what is known to be something else.
            if ((instance == null) || IsCookedAs(instance, typeof(VectorImageResource))
                || IsCookedAs(instance, typeof(GuiDocumentSource))
                || IsCookedAs(instance, typeof(GuiStyleSheetSource))
                || IsCookedAs(instance, typeof(SpriteAtlasSource)))
            {
                return null;
            }

            entry = new TextureImage
            {
                Id = id,
                Texture = m_resources!.Bind<Texture>(id),
            };
            entry.Texture.Retain();
            m_images.Add(entry);
        }

        Refresh(entry);
        return (entry.Uid != 0) ? entry.Key : null;
    }

    /// Frame `name` of the sprite atlas `atlas` names, cut from its sheet's texture; false until
    /// the atlas and its texture have loaded.
    public override bool LoadSprite(ReadOnlySpan<char> atlas, ReadOnlySpan<char> name,
        out SpriteImage sprite)
    {
        sprite = default;
        Atlas? entry = AtlasOf(atlas, out SpriteAtlas? found, out ImageData? sheet);
        return (entry != null) && CutFrame(entry, found!, sheet!, new string(name), out sprite);
    }

    /// Clip `name` of the sprite atlas `atlas` names, its frames cut as LoadSprite cuts one; false
    /// until it has loaded, and for a clip holding a frame the GUI cannot draw.
    public override bool LoadSpriteClip(ReadOnlySpan<char> atlas, ReadOnlySpan<char> name,
        out SpriteClipImage? clip)
    {
        clip = null;
        Atlas? entry = AtlasOf(atlas, out SpriteAtlas? found, out ImageData? sheet);
        SpriteClip? source = found?.FindClip(new string(name));
        if ((entry == null) || (source == null) || (source.Frames.Count == 0))
        {
            return false;
        }

        SpriteClipImage made = new SpriteClipImage
        {
            SecondsPerFrame = source.SecondsPerFrame,
            Loop = source.Loop,
        };
        foreach (string frame in source.Frames)
        {
            if (!CutFrame(entry, found!, sheet!, frame, out SpriteImage cut))
            {
                return false;
            }

            made.Frames.Add(cut);
        }

        clip = made;
        return true;
    }

    /// A document's markup or a sheet's CSS, appended to `outText`.
    public override bool LoadText(ReadOnlySpan<char> path, StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        if (!ParseGuid(path, out Guid id))
        {
            return false;
        }

        Text? entry = null;
        foreach (Text known in m_texts)
        {
            if (known.Id == id)
            {
                entry = known;
            }
        }

        if (entry == null)
        {
            Instance? instance = InstanceOf(id);
            if (instance == null)
            {
                return false;
            }

            ulong productType;
            if (IsCookedAs(instance, typeof(GuiDocumentSource)))
            {
                productType = ResourceManager.ProductTypeIdOf<GuiDocument>();
            }
            else if (IsCookedAs(instance, typeof(GuiStyleSheetSource)))
            {
                productType = ResourceManager.ProductTypeIdOf<GuiStyleSheet>();
            }
            else
            {
                return false;
            }

            entry = new Text
            {
                Id = id,
                Handle = new Proxy<object>(m_resources!.BindHandle(productType, id)),
            };
            entry.Handle.Retain();
            m_texts.Add(entry);
        }

        object? product = entry.Handle.Get;
        entry.Seen = product;
        if (product is GuiDocument document)
        {
            _ = outText.Append(document.Markup);
            return true;
        }

        if (product is GuiStyleSheet sheet)
        {
            _ = outText.Append(sheet.Css);
            return true;
        }

        return false;
    }

    /// A vector image's picture, parsed once per product. Borrowed, kept for the provider's life.
    public override SVGDocument? LoadSvg(ReadOnlySpan<char> path)
    {
        if (!ParseGuid(path, out Guid id))
        {
            return null;
        }

        Picture? entry = null;
        foreach (Picture known in m_pictures)
        {
            if (known.Id == id)
            {
                entry = known;
            }
        }

        if (entry == null)
        {
            Instance? instance = InstanceOf(id);
            if ((instance == null) || !IsCookedAs(instance, typeof(VectorImageResource)))
            {
                return null;
            }

            entry = new Picture
            {
                Id = id,
                Image = m_resources!.Bind<VectorImage>(id),
            };
            entry.Image.Retain();
            m_pictures.Add(entry);
        }

        Refresh(entry);
        return entry.Document;
    }

    /// Brings what was read in line with the current products (a re-cook, a failed load): true
    /// when a document or a sheet read before has changed since the last poll.
    public bool Poll()
    {
        foreach (TextureImage entry in m_images)
        {
            m_imagesArrived = Refresh(entry) || m_imagesArrived;
        }

        foreach (Picture entry in m_pictures)
        {
            Refresh(entry);
        }

        bool changed = false;
        foreach (Text entry in m_texts)
        {
            changed = changed || !ReferenceEquals(entry.Handle.Get, entry.Seen);
        }

        return changed;
    }

    /// Whether a texture an image asked for has arrived since the last call (an image asked before
    /// it loaded got nothing, and asks again as it is laid out next).
    public bool TakeImagesArrived()
    {
        bool arrived = m_imagesArrived;
        m_imagesArrived = false;
        return arrived;
    }

    public void Dispose() => ForgetAll();

    /// Whether `instance` was cooked as `cooked`: the cook names an instance's type by its full
    /// name.
    private static bool IsCookedAs(Instance instance, Type cooked) =>
        instance.TypeName == cooked.FullName;

    private Instance? InstanceOf(Guid id) => m_resources?.Database.GetInstance(id);

    /// The sprite atlas `path` names, once it and its sheet's texture have loaded; `sheet` is the
    /// texture's image key, the one LoadImage gives that texture.
    private Atlas? AtlasOf(ReadOnlySpan<char> path, out SpriteAtlas? atlas, out ImageData? sheet)
    {
        atlas = null;
        sheet = null;
        if (!ParseGuid(path, out Guid id) || (m_resources == null))
        {
            return null;
        }

        Atlas? entry = m_atlases.Find(known => known.Id == id);
        if (entry == null)
        {
            Instance? instance = InstanceOf(id);
            if ((instance == null) || !IsCookedAs(instance, typeof(SpriteAtlasSource)))
            {
                return null;
            }

            entry = new Atlas
            {
                Id = id,
                Sheet = m_resources.Bind<SpriteAtlas>(id),
            };
            entry.Sheet.Retain();
            m_atlases.Add(entry);
        }

        SpriteAtlas? found = entry.Sheet.Get;
        if ((found == null) || (found.TextureId == Guid.Empty))
        {
            return null;
        }

        sheet = LoadImage(found.TextureId.ToString("D"));
        if (sheet == null)
        {
            return null;
        }

        atlas = found;
        return entry;
    }

    /// Frame `name` of `atlas`, cut from `sheet`: its region, and its untrimmed size with the
    /// region's place in it (a frame's offset is centre to centre, y up). A rotated frame would
    /// need a turned quad, which an image does not draw, so it is refused, said once.
    private static bool CutFrame(Atlas entry, SpriteAtlas atlas, ImageData sheet, string name,
        out SpriteImage sprite)
    {
        sprite = default;
        SpriteFrame? frame = atlas.FindFrame(name);
        if ((frame == null) || (frame.Width <= 0) || (frame.Height <= 0))
        {
            return false;
        }

        if (frame.Rotated)
        {
            if (!entry.RotatedLogged)
            {
                entry.RotatedLogged = true;
                GlobalLogger.Log(LogLevel.Warning,
                    $"GUI: sprite atlas {entry.Id} frame {name} is rotated on its sheet; the GUI draws unrotated frames only");
            }

            return false;
        }

        sprite.Sheet = sheet;
        sprite.Region = new Rectangle(frame.X, frame.Y, frame.Width, frame.Height);
        if ((frame.SourceWidth > 0) && (frame.SourceHeight > 0)
            && ((frame.SourceWidth != frame.Width) || (frame.SourceHeight != frame.Height)))
        {
            sprite.FrameSize = new Float2(frame.SourceWidth, frame.SourceHeight);
            sprite.FrameOffset = new Float2(
                ((frame.SourceWidth - frame.Width) * 0.5f) + frame.Offset.X,
                ((frame.SourceHeight - frame.Height) * 0.5f) - frame.Offset.Y);
        }

        return true;
    }

    private void Tell(ImageData? key, TextureViewHandle view)
    {
        if ((m_sink != null) && (key != null))
        {
            m_sink(key, view);
        }
    }

    /// Every binding let go, every entry gone.
    private void ForgetAll()
    {
        foreach (TextureImage entry in m_images)
        {
            entry.Texture.Forget();
        }

        m_images.Clear();
        foreach (Atlas entry in m_atlases)
        {
            entry.Sheet.Forget();
        }

        m_atlases.Clear();
        foreach (Picture entry in m_pictures)
        {
            entry.Image.Forget();
        }

        m_pictures.Clear();
        foreach (Text entry in m_texts)
        {
            entry.Handle.Forget();
        }

        m_texts.Clear();
    }

    /// An image's key in line with its texture's current product: true when the texture has just
    /// arrived (an image that had none has one now).
    private bool Refresh(TextureImage entry)
    {
        Texture? texture = entry.Texture.Get;
        ulong uid = ((texture != null) && texture.View.IsValid) ? texture.Uid : 0;
        if (uid == entry.Uid)
        {
            return false;
        }

        bool arrived = (entry.Uid == 0) && (uid != 0);
        if ((uid != 0) && ((entry.Key == null) || (entry.Key.Width != texture!.Width)
            || (entry.Key.Height != texture.Height)))
        {
            // A key's size is the image's natural size: another size takes a new key, the old one
            // kept for the views that hold it.
            if (entry.Key != null)
            {
                Tell(entry.Key, TextureViewHandle.Invalid);
                m_retired.Add(entry.Key);
            }

            entry.Key = new ImageDataRef(texture!.Width, texture.Height);
        }

        entry.Uid = uid;
        Tell(entry.Key, (uid != 0) ? texture!.View : TextureViewHandle.Invalid);
        return arrived;
    }

    /// A picture parsed again when its vector image's product changed.
    private void Refresh(Picture entry)
    {
        VectorImage? product = entry.Image.Get;
        if (ReferenceEquals(product, entry.Seen))
        {
            return;
        }

        entry.Seen = product;
        if (entry.Document != null)
        {
            m_retiredPictures.Add(entry.Document);
            entry.Document = null;
        }

        if (product == null)
        {
            return;
        }

        if (SVGLoader.Load(product.Svg).TryGetValue(out SVGDocument? parsed))
        {
            entry.Document = parsed;
        }
        else
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"GUI: vector image {entry.Id} does not parse");
        }
    }

    /// A document or a sheet read: its binding, and the product it last answered with.
    private sealed class Text
    {
        public Guid Id;

        /// STORED, so retained; forgotten when the entry goes.
        public Proxy<object> Handle;

        /// Compared only: a replaced product is parked by the manager for frames, so a new one
        /// never takes its address between two polls of a frame.
        public object? Seen;
    }

    /// A vector image's picture, parsed from the product it last saw.
    private sealed class Picture
    {
        public Guid Id;

        /// STORED, so retained; forgotten when the entry goes.
        public Proxy<VectorImage> Image;

        /// Compared only, as Text.Seen is.
        public object? Seen;

        /// Null when the product did not parse, or there is none.
        public SVGDocument? Document;
    }

    /// A sprite atlas an image cut a frame or a clip from.
    private sealed class Atlas
    {
        public Guid Id;

        /// STORED, so retained; forgotten when the entry goes.
        public Proxy<SpriteAtlas> Sheet;

        /// A rotated frame was asked for and refused once.
        public bool RotatedLogged;
    }

    /// A texture's image key.
    private sealed class TextureImage
    {
        public Guid Id;

        /// STORED, so retained; forgotten when the entry goes.
        public Proxy<Texture> Texture;

        /// Null until the texture has loaded.
        public ImageDataRef? Key;

        /// The texture product the key stands for; nought for none (yet).
        public ulong Uid;
    }
}
