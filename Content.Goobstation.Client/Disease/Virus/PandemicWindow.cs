// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Goobstation.Shared.Disease.Virus;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Goobstation.Client.Disease.Virus;

/// <summary>
/// PanD.E.M.I.C. 2200 window: virus analysis, cultures, vaccines and naming.
/// </summary>
public sealed class PandemicWindow : DefaultWindow
{
    public event Action<int>? OnCulture;
    public event Action<string>? OnVaccine;
    public event Action<int, string>? OnRename;
    public event Action? OnEject;

    private readonly Label _beakerLabel;
    private readonly Button _ejectButton;
    private readonly BoxContainer _content;

    public PandemicWindow()
    {
        Title = Loc.GetString("pandemic-window-title");
        MinSize = new Vector2(560, 480);
        SetSize = new Vector2(620, 640);

        var root = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, Margin = new Thickness(4) };

        var header = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
        _beakerLabel = new Label { HorizontalExpand = true };
        _ejectButton = new Button { Text = Loc.GetString("pandemic-eject") };
        _ejectButton.OnPressed += _ => OnEject?.Invoke();
        header.AddChild(_beakerLabel);
        header.AddChild(_ejectButton);
        root.AddChild(header);

        var scroll = new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, Margin = new Thickness(0, 4, 0, 0) };
        _content = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true };
        scroll.AddChild(_content);
        root.AddChild(scroll);

        Contents.AddChild(root);
    }

    public void UpdateState(PandemicBoundUserInterfaceState state)
    {
        _beakerLabel.Text = state.HasBeaker
            ? Loc.GetString("pandemic-beaker", ("name", state.BeakerName ?? string.Empty))
            : Loc.GetString("pandemic-no-beaker");
        _ejectButton.Disabled = !state.HasBeaker;

        _content.RemoveAllChildren();

        if (!state.HasBeaker)
            return;

        if (!state.HasBlood)
        {
            _content.AddChild(new Label { Text = Loc.GetString("pandemic-no-blood") });
            return;
        }

        AddHeader(Loc.GetString("pandemic-viruses"));
        if (state.Viruses.Count == 0)
            _content.AddChild(new Label { Text = Loc.GetString("pandemic-no-viruses"), FontColorOverride = Color.Gray });

        foreach (var virus in state.Viruses)
        {
            AddVirus(virus, state.CultureReady);
        }

        AddHeader(Loc.GetString("pandemic-antibodies"));
        if (state.Antibodies.Count == 0)
            _content.AddChild(new Label { Text = Loc.GetString("pandemic-no-antibodies"), FontColorOverride = Color.Gray });

        foreach (var antibody in state.Antibodies)
        {
            var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
            row.AddChild(new Label { Text = antibody.Name, HorizontalExpand = true, ClipText = true });
            var button = new Button
            {
                Text = Loc.GetString(state.VaccineReady ? "pandemic-make-vaccine" : "pandemic-recharging"),
                Disabled = !state.VaccineReady,
            };
            var id = antibody.Id;
            button.OnPressed += _ => OnVaccine?.Invoke(id);
            row.AddChild(button);
            _content.AddChild(row);
        }
    }

    private void AddHeader(string text)
    {
        _content.AddChild(new Label { Text = text, StyleClasses = { "LabelHeading" }, Margin = new Thickness(0, 6, 0, 2) });
    }

    private void AddVirus(PandemicVirusInfo virus, bool cultureReady)
    {
        var panel = new PanelContainer { StyleClasses = { "AngleRect" }, Margin = new Thickness(0, 2) };
        var box = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, Margin = new Thickness(4) };
        panel.AddChild(box);

        var nameRow = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
        nameRow.AddChild(new Label { Text = virus.Name, HorizontalExpand = true, FontColorOverride = Color.LightSkyBlue });

        if (virus.CanRename)
        {
            var edit = new LineEdit { PlaceHolder = Loc.GetString("pandemic-name-placeholder"), MinWidth = 160 };
            var rename = new Button { Text = Loc.GetString("pandemic-rename") };
            var index = virus.Index;
            rename.OnPressed += _ => OnRename?.Invoke(index, edit.Text);
            nameRow.AddChild(edit);
            nameRow.AddChild(rename);
        }

        var culture = new Button
        {
            Text = Loc.GetString(cultureReady ? "pandemic-make-culture" : "pandemic-recharging"),
            Disabled = !cultureReady,
        };
        var cultureIndex = virus.Index;
        culture.OnPressed += _ => OnCulture?.Invoke(cultureIndex);
        nameRow.AddChild(culture);
        box.AddChild(nameRow);

        AddLine(box, "pandemic-agent", virus.Agent);
        if (!string.IsNullOrEmpty(virus.Description))
            AddLine(box, "pandemic-description", virus.Description);
        AddLine(box, "pandemic-spread", virus.Spread);
        AddLine(box, "pandemic-severity", virus.Severity);
        AddLine(box, "pandemic-cure", virus.Cure);

        if (virus.Advanced)
        {
            box.AddChild(new Label
            {
                Text = Loc.GetString("pandemic-stats",
                    ("resistance", virus.Resistance),
                    ("stealth", virus.Stealth),
                    ("speed", virus.StageSpeed),
                    ("transmission", virus.Transmission)),
            });

            if (virus.Symptoms.Count == 0)
                box.AddChild(new Label { Text = Loc.GetString("pandemic-no-symptoms"), FontColorOverride = Color.Gray });

            foreach (var symptom in virus.Symptoms)
            {
                AddSymptom(box, symptom);
            }
        }

        _content.AddChild(panel);
    }

    private static void AddLine(BoxContainer box, string loc, string value)
    {
        box.AddChild(new RichTextLabel
        {
            Text = Loc.GetString(loc, ("value", value)),
        });
    }

    private static void AddSymptom(BoxContainer box, PandemicSymptomInfo symptom)
    {
        var symptomBox = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, Margin = new Thickness(12, 4, 0, 0) };

        var title = symptom.Neutered
            ? Loc.GetString("pandemic-symptom-neutered", ("name", symptom.Name), ("level", symptom.Level))
            : Loc.GetString("pandemic-symptom", ("name", symptom.Name), ("level", symptom.Level));
        symptomBox.AddChild(new Label { Text = title, FontColorOverride = symptom.Neutered ? Color.Gray : Color.Gold });
        symptomBox.AddChild(new RichTextLabel { Text = symptom.Description });
        symptomBox.AddChild(new Label
        {
            Text = Loc.GetString("pandemic-stats",
                ("resistance", symptom.Resistance),
                ("stealth", symptom.Stealth),
                ("speed", symptom.StageSpeed),
                ("transmission", symptom.Transmission)),
            FontColorOverride = Color.DarkGray,
        });
        symptomBox.AddChild(new Label
        {
            Text = Loc.GetString("pandemic-symptom-cure", ("cure", symptom.Cure)),
            FontColorOverride = symptom.CureColor,
        });

        foreach (var threshold in symptom.Thresholds)
        {
            symptomBox.AddChild(new RichTextLabel
            {
                Text = Loc.GetString(threshold.Met ? "pandemic-threshold-met" : "pandemic-threshold-unmet",
                    ("desc", threshold.Description)),
            });
        }

        box.AddChild(symptomBox);
    }
}
