module Components

open System
open Giraffe.ViewEngine

/// Renders a [Remix Icon](https://remixicon.com) with a custom class.
///
/// Icons come in `-line` and `-fill` styles, e.g. `ri-close-line` or
/// `ri-close-fill`. You can customize the size and color of the icon by
/// setting width, height and text color classes. Passing a class replaces the
/// default `size-4` used by `icon`.
///
/// Icons are extracted from `node_modules/remixicon` and bundled into the
/// compiled app.css by the plugin in `assets/vendor/remixicon.js`. The icon
/// name must appear as a literal string in the source so Tailwind can find it.
///
/// ## Examples
///
///     icon "ri-close-line"
///     iconWith "ri-loader-4-line" "ml-1 size-3 motion-safe:animate-spin"
let iconWith (name: string) (cls: string) : XmlNode =
    if not (name.StartsWith("ri-", StringComparison.Ordinal)) then
        invalidArg (nameof name) $"icon name must start with \"ri-\", got \"{name}\""

    span [ _class $"{name} {cls}" ] []

/// Renders a Remix Icon with the default `size-4` class.
let icon (name: string) : XmlNode = iconWith name "size-4"
