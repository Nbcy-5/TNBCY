using Godot;

namespace TNBCY
{
    // Copyright line on the main menu and the ABOUT & LICENCES screen. Menu only, no gameplay.
    // Legal copyright owner: Neelam Bhanu chander Yadav (see Legal/). On screen the brand TNBCY is shown.
    public partial class FrontEnd
    {
        Control aboutScr; RichTextLabel aboutText;

        // Deferred, so it runs after Main has called Setup() and the home screen exists.
        public override void _Ready() { Callable.From(BuildAbout).CallDeferred(); }

        void BuildAbout()
        {
            if (home == null || aboutScr != null) return;
            var title = Ui.MakeLabel("TNBCY OPEN WORLD TRAIN SIMULATOR", 16, Ui.GoldHi, true, HorizontalAlignment.Center);
            Ui.Place(title, .5f, 0, .5f, 0, -300, 236, 300, 258); home.AddChild(title);
            var copy = Ui.MakeLabel("Copyright © 2026 TNBCY.", 14, Ui.Dim, false, HorizontalAlignment.Center);
            Ui.Place(copy, .5f, 1, .5f, 1, -240, -40, 240, -14); home.AddChild(copy);
            var open = Ui.MakeButton("ABOUT & LICENCES", 17, false, new Vector2(220, 48));
            Ui.Place(open, 1, 0, 1, 0, -250, 24, -30, 72); home.AddChild(open); open.Pressed += OpenAbout;

            aboutScr = Screen(); Label sub; Header(aboutScr, "ABOUT & LICENCES", out sub); sub.Text = "TNBCY";
            BackButton(aboutScr, () => { aboutScr.Visible = false; Open(home); });
            var sc = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
            Ui.Place(sc, 0, 0, 1, 1, 60, 130, -60, -30); aboutScr.AddChild(sc); TuneScroll(sc);
            aboutText = new RichTextLabel { BbcodeEnabled = false, FitContent = true, ScrollActive = false, MouseFilter = MouseFilterEnum.Pass, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            aboutText.AddThemeFontSizeOverride("normal_font_size", 17); sc.AddChild(aboutText);
            home.VisibilityChanged += () => { if (home.Visible) aboutScr.Visible = false; };
        }

        void OpenAbout()
        {
            if (aboutText.Text.Length == 0)
            {
                try { aboutText.Text = AboutBody(); }
                catch (System.Exception e) { aboutText.Text = "Licences could not be loaded: " + e.Message; }
            }
            home.Visible = false; aboutScr.Visible = true;
        }

        static string AboutBody()
        {
            var s = new System.Text.StringBuilder();
            s.Append("TNBCY Open World Train Simulator\nCopyright © 2026 TNBCY. All Rights Reserved.\nThird-party material belongs to its owners.\n\n");
            s.Append("CREDITS\nPine trees: JVC pine trees by Jan K. (non-commercial licence).\n\n");
            s.Append("GODOT ENGINE\nThis game uses Godot Engine, available under the following licence:\n\n");
            s.Append(Engine.GetLicenseText()).Append("\n\n.NET runtime: MIT licence, Copyright (c) .NET Foundation and Contributors.\n\n");
            s.Append("POPPINS FONT\n").Append(FontLicense).Append("\n\nCOMPONENTS INSIDE GODOT\n");
            foreach (var part in Engine.GetCopyrightInfo())
            {
                s.Append("\n").Append(part["name"].AsString()).Append("\n");
                foreach (var p in part["parts"].AsGodotArray())
                {
                    var d = p.AsGodotDictionary();
                    foreach (var c in d["copyright"].AsStringArray()) s.Append("  (c) ").Append(c).Append("\n");
                    s.Append("  Licence: ").Append(d["license"].AsString()).Append("\n");
                }
            }
            s.Append("\nLICENCE TEXTS\n");
            foreach (var kv in Engine.GetLicenseInfo()) s.Append("\n").Append(kv.Key.ToString()).Append("\n\n").Append(kv.Value.ToString()).Append("\n");
            return s.ToString();
        }

        const string FontLicense = @"Copyright 2020 The Poppins Project Authors (https://github.com/itfoundry/Poppins)

This Font Software is licensed under the SIL Open Font License, Version 1.1.
This license is copied below, and is also available with a FAQ at:
http://scripts.sil.org/OFL


-----------------------------------------------------------
SIL OPEN FONT LICENSE Version 1.1 - 26 February 2007
-----------------------------------------------------------

PREAMBLE
The goals of the Open Font License (OFL) are to stimulate worldwide
development of collaborative font projects, to support the font creation
efforts of academic and linguistic communities, and to provide a free and
open framework in which fonts may be shared and improved in partnership
with others.

The OFL allows the licensed fonts to be used, studied, modified and
redistributed freely as long as they are not sold by themselves. The
fonts, including any derivative works, can be bundled, embedded, 
redistributed and/or sold with any software provided that any reserved
names are not used by derivative works. The fonts and derivatives,
however, cannot be released under any other type of license. The
requirement for fonts to remain under this license does not apply
to any document created using the fonts or their derivatives.

DEFINITIONS
""Font Software"" refers to the set of files released by the Copyright
Holder(s) under this license and clearly marked as such. This may
include source files, build scripts and documentation.

""Reserved Font Name"" refers to any names specified as such after the
copyright statement(s).

""Original Version"" refers to the collection of Font Software components as
distributed by the Copyright Holder(s).

""Modified Version"" refers to any derivative made by adding to, deleting,
or substituting -- in part or in whole -- any of the components of the
Original Version, by changing formats or by porting the Font Software to a
new environment.

""Author"" refers to any designer, engineer, programmer, technical
writer or other person who contributed to the Font Software.

PERMISSION & CONDITIONS
Permission is hereby granted, free of charge, to any person obtaining
a copy of the Font Software, to use, study, copy, merge, embed, modify,
redistribute, and sell modified and unmodified copies of the Font
Software, subject to the following conditions:

1) Neither the Font Software nor any of its individual components,
in Original or Modified Versions, may be sold by itself.

2) Original or Modified Versions of the Font Software may be bundled,
redistributed and/or sold with any software, provided that each copy
contains the above copyright notice and this license. These can be
included either as stand-alone text files, human-readable headers or
in the appropriate machine-readable metadata fields within text or
binary files as long as those fields can be easily viewed by the user.

3) No Modified Version of the Font Software may use the Reserved Font
Name(s) unless explicit written permission is granted by the corresponding
Copyright Holder. This restriction only applies to the primary font name as
presented to the users.

4) The name(s) of the Copyright Holder(s) or the Author(s) of the Font
Software shall not be used to promote, endorse or advertise any
Modified Version, except to acknowledge the contribution(s) of the
Copyright Holder(s) and the Author(s) or with their explicit written
permission.

5) The Font Software, modified or unmodified, in part or in whole,
must be distributed entirely under this license, and must not be
distributed under any other license. The requirement for fonts to
remain under this license does not apply to any document created
using the Font Software.

TERMINATION
This license becomes null and void if any of the above conditions are
not met.

DISCLAIMER
THE FONT SOFTWARE IS PROVIDED ""AS IS"", WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO ANY WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT
OF COPYRIGHT, PATENT, TRADEMARK, OR OTHER RIGHT. IN NO EVENT SHALL THE
COPYRIGHT HOLDER BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY,
INCLUDING ANY GENERAL, SPECIAL, INDIRECT, INCIDENTAL, OR CONSEQUENTIAL
DAMAGES, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING
FROM, OUT OF THE USE OR INABILITY TO USE THE FONT SOFTWARE OR FROM
OTHER DEALINGS IN THE FONT SOFTWARE.";
    }
}
