# Image AspectFill

Status: Resolved

MAUI `Image Aspect="AspectFill"` crops the bitmap to the control bounds. TalkDSL emits `aspect: #fill`. The Live host uses `Stretch.UniformToFill` and, when `width:` is omitted, stretches the image to the parent. `AspectFit` still emits `aspectFit` and letterboxes.

Remote `http`/`https` images are requested as JPEG, PNG, or WebP. Listing AVIF first makes Unsplash return a format Avalonia cannot decode, so the card stays a gray filename placeholder.

When the URL leaf matches a file under `Assets/` (e.g. `https://aka.ms/campus.jpg` → `Assets/campus.jpg`), Live loads the local file first so ControlGallery ImageDemo paints without waiting on redirects.
