using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;
using Microsoft.Win32;
using NVec = System.Numerics.Vector3;

namespace ImplantPlan
{
    /// <summary>
    /// Módulo Férulas (ventana construida en código): arcada + límite dibujado + dirección de inserción con mapa de socavados +
    /// cáscara con espesor / holgura / borde / superficie oclusal + dimensión vertical y mapa de contactos. Los algoritmos están en Core/Splint.cs.
    /// </summary>
    public sealed partial class SplintWindow : Window
    {
        enum Pick { None, Border, Ramp }
        enum View { Normal, Socavados, ContactosArcada, ContactosFerula }

        readonly Action<string, TriMesh> addAsModel;
        readonly HelixViewport3D view = new HelixViewport3D();
        readonly ModelVisual3D archVisual = new ModelVisual3D(), antagVisual = new ModelVisual3D(), splintVisual = new ModelVisual3D(), markVisual = new ModelVisual3D();
        readonly StackPanel leftPanel = new StackPanel();
        readonly TextBlock infoText = new TextBlock(), msgText = new TextBlock(), legendText = new TextBlock();
        readonly List<NVec> border = new List<NVec>(), ramps = new List<NVec>();
        TriMesh arch, antagOriginal, antagRest, antagNow, splint;
        string archName = "arcada";
        Pick pick = Pick.None;
        View mode = View.Normal;
        bool busy;
        Brush bgBrush, txtBrush, dimBrush;

        ComboBox removalAxis, borderKind, coverage, occlusal, hingeDir, viewCombo, splintArch, excursion;
        TextBox tiltX, tiltY, borderOffset, thickness, gap, voxel, imprintGap, opening, hingeAngle, hingeDist;
        TextBox excMm, condAngle, bennett, interCond, rampH, rampL, rampW;
        Button borderBtn, rampBtn, genBtn, exportBtn, addBtn;

        public SplintWindow(Action<string, TriMesh> addAsModel)
        { Escape.Cancela(this, () => busy);
            this.addAsModel = addAsModel;
            try { Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Blewsky;component/Theme.xaml") }); }
            catch (Exception ex) { ErrorLog.Add(ex, "Férulas: tema"); }
            bgBrush = TryFindResource("Bg") as Brush ?? new SolidColorBrush(Color.FromRgb(0x0E, 0x1A, 0x2B));
            txtBrush = TryFindResource("Txt") as Brush ?? new SolidColorBrush(Color.FromRgb(0xE3, 0xEE, 0xFA));
            dimBrush = TryFindResource("TxtDim") as Brush ?? new SolidColorBrush(Color.FromRgb(0x9F, 0xB6, 0xD3));
            Title = "Férulas oclusales y placas";
            Width = 1220; Height = 780; MinWidth = 960; MinHeight = 580;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = bgBrush; Foreground = txtBrush;

            var root = new DockPanel();
            var top = new WrapPanel { Margin = new Thickness(8, 6, 8, 6) };
            DockPanel.SetDock(top, Dock.Top);
            top.Children.Add(Btn("Abrir arcada a ferulizar (STL)...", () => OpenArch(true), true));
            top.Children.Add(Btn("Abrir arcada opuesta (opcional)...", () => OpenArch(false)));
            exportBtn = Btn("Exportar STL...", ExportStl); addBtn = Btn("Agregar al proyecto", AddToProject);
            top.Children.Add(exportBtn); top.Children.Add(addBtn);
            root.Children.Add(top);

            var status = new Border { BorderBrush = dimBrush, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(10, 5, 10, 5) };
            DockPanel.SetDock(status, Dock.Bottom);
            var st = new StackPanel();
            infoText.FontWeight = FontWeights.SemiBold; infoText.TextWrapping = TextWrapping.Wrap;
            msgText.Foreground = dimBrush; msgText.TextWrapping = TextWrapping.Wrap;
            legendText.Foreground = dimBrush; legendText.FontSize = 11; legendText.TextWrapping = TextWrapping.Wrap;
            st.Children.Add(infoText); st.Children.Add(msgText); st.Children.Add(legendText);
            status.Child = st;
            root.Children.Add(status);

            var scroll = new ScrollViewer { Width = 350, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = leftPanel, Padding = new Thickness(6) };
            DockPanel.SetDock(scroll, Dock.Left);
            BuildSections();
            root.Children.Add(scroll);

            view.ModelUpDirection = new Vector3D(0, 0, 1);
            view.Background = new SolidColorBrush(Color.FromRgb(0x08, 0x11, 0x1F));
            view.ShowCoordinateSystem = true; view.ShowViewCube = true;
            view.Children.Add(new DefaultLights());
            view.Children.Add(archVisual); view.Children.Add(antagVisual); view.Children.Add(splintVisual); view.Children.Add(markVisual);
            view.MouseLeftButtonDown += ViewDown;
            root.Children.Add(view);
            Content = root;
            Refresh(true);
            Say("Empezá con \"Abrir arcada a ferulizar\" (STL de la arcada superior o inferior). Los datos de los pacientes quedan en tu computadora.");
        }

        // =====================================================================
        //  Interfaz
        // =====================================================================
        Button Btn(string text, Action click, bool accent = false)
        {
            var b = new Button { Content = text, Margin = new Thickness(0, 6, 6, 0), Padding = new Thickness(10, 4, 10, 4), HorizontalAlignment = HorizontalAlignment.Left };
            b.Click += (s, e) => click();
            if (accent) { var style = TryFindResource("AccentBtn") as Style; if (style != null) b.Style = style; }
            return b;
        }
        TextBlock Lbl(string t) { return new TextBlock { Text = t, Margin = new Thickness(0, 6, 0, 2), TextWrapping = TextWrapping.Wrap, Foreground = dimBrush }; }
        TextBox Box(string v, double w = 64) { return new TextBox { Text = v, Width = w, Margin = new Thickness(0, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center }; }
        ComboBox Combo(params string[] items) { var c = new ComboBox { Margin = new Thickness(0, 2, 8, 2), MinWidth = 150 }; foreach (var i in items) c.Items.Add(i); c.SelectedIndex = 0; return c; }
        StackPanel Row(params UIElement[] els) { var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) }; foreach (var e in els) p.Children.Add(e); return p; }
        TextBlock Tag(string t) { return new TextBlock { Text = t, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }; }
        Expander Sec(string title, bool open, params UIElement[] content)
        {
            var sp = new StackPanel { Margin = new Thickness(8, 4, 4, 10) };
            foreach (var c in content) sp.Children.Add(c);
            return new Expander { Header = title, Content = sp, IsExpanded = open, Foreground = txtBrush, Margin = new Thickness(0, 0, 0, 4) };
        }
        static double Num(TextBox t, double def)
        {
            double v;
            return double.TryParse((t.Text ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : def;
        }

        void BuildSections()
        {
            // ---- dirección de inserción ----
            splintArch = Combo("La férula va en la arcada SUPERIOR", "La férula va en la arcada INFERIOR");
            removalAxis = Combo("Se retira hacia +Z (arriba)", "Se retira hacia −Z (abajo)", "Se retira hacia +Y", "Se retira hacia −Y", "Se retira hacia +X", "Se retira hacia −X");
            removalAxis.SelectionChanged += (s, e) => ViewChanged();
            tiltX = Box("0"); tiltY = Box("0");
            viewCombo = Combo("Vista normal", "Mapa de socavados", "Contactos: arcada – antagonista", "Contactos: férula – antagonista");
            viewCombo.SelectionChanged += (s, e) => ViewChanged();
            leftPanel.Children.Add(Sec("1. Dirección de inserción y socavados", true,
                splintArch,
                Lbl("Elegí hacia dónde se retira la férula (el lado de la masticación, hacia la arcada opuesta) y, si hace falta, inclinala:"),
                removalAxis,
                Row(Tag("Inclinación X (°):"), tiltX, Tag("Y (°):"), tiltY),
                Row(Btn("Sugerir dirección", SuggestDirection), Btn("Aplicar", ViewChanged)),
                Lbl("Ver en la arcada:"), viewCombo,
                Lbl("En el mapa de socavados: verde = sin socavado, amarillo = poco, rojo = socavado que el blockout va a rellenar.")));

            // ---- límite ----
            borderBtn = Btn("Dibujar el límite sobre la malla", ToggleBorder, true);
            borderKind = Combo("Borde festoneado (sigue la curva)", "Borde recto (plano)");
            coverage = Combo("Herradura (solo los dientes)", "Placa completa (todo dentro de la curva)");
            borderOffset = Box("0");
            leftPanel.Children.Add(Sec("2. Límite de la férula", true,
                Lbl("Dibujá una curva CERRADA alrededor de la arcada con clics en la malla: por vestibular, por lingual / palatino y cerrando por distal."),
                borderBtn,
                Row(Btn("Quitar último punto", () => { if (border.Count > 0) { border.RemoveAt(border.Count - 1); Marks(); } }), Btn("Borrar curva", () => { border.Clear(); Marks(); })),
                borderKind, coverage,
                Row(Tag("Subir (+) / bajar (−) el borde (mm):"), borderOffset)));

            // ---- cáscara ----
            thickness = Box("2.0"); gap = Box("0.10"); voxel = Box("0.15"); imprintGap = Box("0.0");
            occlusal = Combo("Superficie oclusal plana", "Plana con rampas caninas", "Con indentaciones del antagonista (posición actual)", "Con indentaciones dinámicas (reposo + protrusiva y laterales)", "Siguiendo la anatomía (cáscara pareja)");
            rampH = Box("2.0", 48); rampL = Box("6.0", 48); rampW = Box("4.5", 48);
            rampBtn = Btn("Marcar rampas caninas: clic en el canino", ToggleRamp);
            leftPanel.Children.Add(Sec("3. Cáscara", true,
                Row(Tag("Espesor mínimo (mm):"), thickness),
                Row(Tag("Holgura (mm):"), gap, Tag("Vóxel (mm):"), voxel),
                Lbl("Menos vóxel = más ajuste y más memoria / tiempo (0,15 mm es lo recomendado; 0,25 mm para probar rápido)."),
                occlusal,
                Row(Tag("Holgura de las indentaciones (mm):"), imprintGap),
                rampBtn,
                Row(Tag("Rampa: alto"), rampH, Tag("largo"), rampL, Tag("ancho"), rampW),
                Btn("Borrar rampas", () => { ramps.Clear(); Marks(); }),
                Lbl("Las rampas caninas son una cuña simple que el profesional debe ajustar en boca. La anatomía oclusal automática es limitada.")));

            // ---- dimensión vertical y articulador ----
            opening = Box("0"); hingeAngle = Box("0"); hingeDist = Box("90");
            hingeDir = Combo("Atrás = +Y", "Atrás = −Y", "Atrás = +X", "Atrás = −X");
            excursion = Combo("Sin excursión (reposo)", "Protrusiva", "Lateral derecha", "Lateral izquierda", "Apertura (giro, en °)");
            excMm = Box("3"); condAngle = Box("35"); bennett = Box("12"); interCond = Box("100");
            leftPanel.Children.Add(Sec("4. Dimensión vertical y articulador", false,
                Lbl("Se mueve la arcada opuesta para ver los contactos. Los valores del articulador son PROMEDIOS, no los de tu paciente."),
                Row(Tag("Apertura (mm):"), opening),
                Row(Tag("Giro sobre la bisagra (°):"), hingeAngle),
                hingeDir,
                Row(Tag("Distancia a la bisagra (mm):"), hingeDist),
                Lbl("Excursión desde esa posición:"), excursion,
                Row(Tag("Recorrido (mm o °):"), excMm),
                Row(Tag("Guía condílea (°):"), condAngle, Tag("Bennett (°):"), bennett),
                Row(Tag("Distancia entre cóndilos (mm):"), interCond),
                Btn("Aplicar a la arcada opuesta", ApplyOpening),
                Btn("Analizar todas las excursiones", AnalyzeExcursions),
                Btn("Agregar desprogramador anterior...", Desprogramar),
                Lbl("Apertura positiva = la arcada opuesta se aleja a lo largo de la dirección de retiro. Las indentaciones dinámicas barren la protrusiva y las dos laterales hasta el recorrido indicado.")));

            // ---- generar ----
            genBtn = Btn("Generar la férula", Generate, true);
            leftPanel.Children.Add(Sec("5. Generar", true,
                genBtn,
                Lbl("El blockout rellena los socavados según la dirección elegida, deja la holgura y el espesor pedidos y corta el borde. Revisá siempre la férula y probala sobre un modelo impreso antes de usarla.")));
        }

        // =====================================================================
        //  Estado y vista
        // =====================================================================
        void Say(string m) { msgText.Text = m; }

        NVec Removal()
        {
            int a = Math.Max(0, removalAxis.SelectedIndex);
            NVec d = a == 0 ? NVec.UnitZ : a == 1 ? -NVec.UnitZ : a == 2 ? NVec.UnitY : a == 3 ? -NVec.UnitY : a == 4 ? NVec.UnitX : -NVec.UnitX;
            var q = System.Numerics.Quaternion.CreateFromYawPitchRoll((float)(Num(tiltY, 0) * Math.PI / 180), (float)(Num(tiltX, 0) * Math.PI / 180), 0);
            return NVec.Normalize(NVec.Transform(d, q));
        }

        void SuggestDirection()
        {
            if (arch == null) { Say("Primero abrí la arcada."); return; }
            var d = MeshOps.SuggestInsertion(arch, 400);
            // se elige el eje principal más cercano y la inclinación restante
            NVec[] axes = { NVec.UnitZ, -NVec.UnitZ, NVec.UnitY, -NVec.UnitY, NVec.UnitX, -NVec.UnitX };
            int best = 0; float bd = -2;
            for (int i = 0; i < axes.Length; i++) { float dp = NVec.Dot(axes[i], d); if (dp > bd) { bd = dp; best = i; } }
            removalAxis.SelectedIndex = best;
            double tx = 0, ty = 0;
            if (best <= 1) { tx = Math.Asin(Math.Max(-1, Math.Min(1, -d.Y * (best == 0 ? 1 : -1)))) * 180 / Math.PI; ty = Math.Asin(Math.Max(-1, Math.Min(1, d.X * (best == 0 ? 1 : -1)))) * 180 / Math.PI; }
            tiltX.Text = tx.ToString("0.#", CultureInfo.InvariantCulture); tiltY.Text = ty.ToString("0.#", CultureInfo.InvariantCulture);
            ViewChanged();
            Say("Dirección sugerida: la que deja menos superficie mirando hacia atrás (aproximada). Revisá el mapa de socavados y ajustala con la inclinación.");
        }

        void ViewChanged()
        {
            if (viewCombo == null) return;
            mode = (View)Math.Max(0, viewCombo.SelectedIndex);
            Refresh(false);
        }

        // mapa de colores por coordenada de textura
        static GeometryModel3D ColorModel(TriMesh m, float[] scalar, float max, GradientStopCollection stops)
        {
            var g = new MeshGeometry3D();
            var pts = new Point3DCollection(m.V.Count); var tc = new PointCollection(m.V.Count);
            for (int i = 0; i < m.V.Count; i++)
            {
                pts.Add(new Point3D(m.V[i].X, m.V[i].Y, m.V[i].Z));
                tc.Add(new Point(Math.Max(0, Math.Min(1, scalar[i] / max)), 0.5));
            }
            g.Positions = pts; g.TextureCoordinates = tc; g.TriangleIndices = new Int32Collection(m.T);
            var brush = new LinearGradientBrush(stops, 0.0);   // de izquierda (0) a derecha (1)
            var mat = new DiffuseMaterial(brush);
            return new GeometryModel3D(g, mat) { BackMaterial = mat };
        }
        static MeshGeometry3D Geom(TriMesh m)
        {
            var g = new MeshGeometry3D();
            var pts = new Point3DCollection(m.V.Count);
            foreach (var v in m.V) pts.Add(new Point3D(v.X, v.Y, v.Z));
            g.Positions = pts; g.TriangleIndices = new Int32Collection(m.T);
            return g;
        }
        static GeometryModel3D Solid(TriMesh m, Color c) { var mat = new DiffuseMaterial(new SolidColorBrush(c)); return new GeometryModel3D(Geom(m), mat) { BackMaterial = mat }; }

        static GradientStopCollection UndercutStops()
        {
            return new GradientStopCollection { new GradientStop(Color.FromRgb(60, 200, 90), 0.0), new GradientStop(Color.FromRgb(60, 200, 90), 0.04),
                                                new GradientStop(Color.FromRgb(240, 220, 50), 0.15), new GradientStop(Color.FromRgb(240, 60, 50), 0.5), new GradientStop(Color.FromRgb(140, 20, 40), 1.0) };
        }
        static GradientStopCollection ContactStops()
        {   // distancia 0..3 mm: rojo (contacto) → amarillo (0,5) → verde (1,5) → azul
            return new GradientStopCollection { new GradientStop(Color.FromRgb(230, 40, 40), 0.0), new GradientStop(Color.FromRgb(230, 40, 40), 0.04),
                                                new GradientStop(Color.FromRgb(240, 220, 50), 0.17), new GradientStop(Color.FromRgb(60, 200, 90), 0.5), new GradientStop(Color.FromRgb(70, 120, 230), 1.0) };
        }

        void Refresh(bool zoom)
        {
            addBtn.IsEnabled = splint != null && addAsModel != null; exportBtn.IsEnabled = splint != null;
            genBtn.IsEnabled = arch != null && !busy;
            legendText.Text = "";
            if (arch == null) { archVisual.Content = null; infoText.Text = "Sin arcada."; }
            else
            {
                try
                {
                    var removal = Removal();
                    if (mode == View.Socavados)
                    {
                        var uc = MeshOps.UndercutMap(arch, removal, 0.2);
                        archVisual.Content = ColorModel(arch, uc, 1.0f, UndercutStops());
                        double frac = uc.Count(x => x > 0.1f) / (double)Math.Max(1, uc.Length);
                        legendText.Text = "Socavados: " + (frac * 100).ToString("0") + " % de la superficie tiene más de 0,1 mm de socavado en esta dirección (rojo = 0,5 mm o más). El blockout los rellena.";
                    }
                    else if (mode == View.ContactosArcada && antagNow != null)
                    {
                        var d = MeshOps.DistanceMap(arch, antagNow, 3.0);
                        archVisual.Content = ColorModel(arch, d, 3.0f, ContactStops());
                        legendText.Text = "Contactos arcada – antagonista: rojo = toca (menos de 0,1 mm), amarillo = 0,5 mm, verde = 1,5 mm, azul = 3 mm o más." + " " + ContactReport.Text(arch, d);
                    }
                    else archVisual.Content = Solid(arch, Color.FromRgb(225, 215, 195));
                }
                catch (Exception ex) { ErrorLog.Add(ex, "Férulas: mapa"); archVisual.Content = Solid(arch, Color.FromRgb(225, 215, 195)); Say("No se pudo calcular el mapa: " + ex.Message); }
                infoText.Text = arch.T.Count.ToString("N0") + " triángulos en " + archName + (antagNow != null ? " · arcada opuesta cargada" : "") +
                                (splint != null ? " · férula: " + splint.T.Count.ToString("N0") + " triángulos" : "");
            }
            antagVisual.Content = antagNow != null ? Solid(antagNow, Color.FromArgb(110, 160, 190, 235)) : null;
            if (splint != null)
            {
                if (mode == View.ContactosFerula && antagNow != null)
                {
                    var d = MeshOps.DistanceMap(splint, antagNow, 3.0);
                    splintVisual.Content = ColorModel(splint, d, 3.0f, ContactStops());
                    legendText.Text = "Contactos férula – antagonista: rojo = toca, amarillo = 0,5 mm, verde = 1,5 mm, azul = 3 mm o más.";
                }
                else splintVisual.Content = Solid(splint, Color.FromArgb(235, 90, 200, 230));
            }
            else splintVisual.Content = null;
            Marks();
            if (zoom && arch != null) view.ZoomExtents();
        }

        void Marks()
        {
            markVisual.Children.Clear();
            if (arch == null) return;
            System.Numerics.Vector3 mn, mx; MeshOps.Bounds(arch, out mn, out mx);
            double r = Math.Max(0.1, (mx - mn).Length() * 0.006);
            foreach (var p in border) markVisual.Children.Add(new SphereVisual3D { Center = new Point3D(p.X, p.Y, p.Z), Radius = r, Fill = Brushes.Orange });
            foreach (var p in ramps) markVisual.Children.Add(new SphereVisual3D { Center = new Point3D(p.X, p.Y, p.Z), Radius = r * 1.4, Fill = Brushes.MediumPurple });
            if (border.Count >= 2)
            {
                var pts = new Point3DCollection();
                for (int i = 0; i < border.Count; i++)
                {
                    var a = border[i]; var b = border[(i + 1) % border.Count];
                    if (i + 1 == border.Count && border.Count < 3) break;
                    pts.Add(new Point3D(a.X, a.Y, a.Z)); pts.Add(new Point3D(b.X, b.Y, b.Z));
                }
                markVisual.Children.Add(new LinesVisual3D { Points = pts, Color = Colors.Orange, Thickness = 2 });
            }
        }

        // =====================================================================
        //  Archivos
        // =====================================================================
        async void OpenArch(bool main)
        {
            var dlg = new OpenFileDialog { Filter = "Modelos 3D (*.stl;*.ply;*.obj)|*.stl;*.ply;*.obj|Todos|*.*" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                busy = true; Mouse.OverrideCursor = Cursors.Wait; Say("Leyendo el archivo...");
                string p = dlg.FileName;
                var m = await Task.Run(() => ScanReader.Read(p));
                if (main) { arch = m; archName = Path.GetFileNameWithoutExtension(p); splint = null; border.Clear(); ramps.Clear(); }
                else { antagOriginal = m; antagRest = m; antagNow = m; }
                busy = false;
                Refresh(main);
                if (!main) ApplyOpening();
                Say((main ? "Arcada cargada. " : "Arcada opuesta cargada. ") + "Ahora elegí la dirección de inserción y dibujá el límite.");
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Férulas: abrir arcada"); Say("No se pudo leer el archivo: " + ex.Message); MessageBox.Show(this, ex.Message, "No se pudo leer el archivo", MessageBoxButton.OK, MessageBoxImage.Error); }
            finally { busy = false; Mouse.OverrideCursor = null; }
        }

        async void ExportStl()
        {
            if (splint == null) return;
            var dlg = new SaveFileDialog { Filter = "STL binario (*.stl)|*.stl", FileName = archName + "-ferula.stl" };
            if (dlg.ShowDialog(this) != true) return;
            try { string p = dlg.FileName; var m = splint; await Task.Run(() => MeshTools.WriteStl(p, m, "ferula")); Say("STL guardado: " + p); }
            catch (Exception ex) { ErrorLog.Add(ex, "Férulas: exportar"); Say("No se pudo guardar: " + ex.Message); }
        }

        void AddToProject()
        {
            if (splint == null || addAsModel == null) return;
            addAsModel("Férula " + archName, splint);
            Say("La férula se agregó al proyecto (visible en el 3D principal y guardada en el .bsproj).");
        }

        // =====================================================================
        //  Curva, rampas y dimensión vertical
        // =====================================================================
        void ToggleBorder()
        {
            pick = pick == Pick.Border ? Pick.None : Pick.Border; UpdatePick();
            if (pick == Pick.Border) Say("Clic izquierdo en la malla para marcar el límite (curva cerrada alrededor de los dientes). Girá con el botón derecho.");
        }
        void ToggleRamp()
        {
            pick = pick == Pick.Ramp ? Pick.None : Pick.Ramp; UpdatePick();
            if (pick == Pick.Ramp) Say("Clic en cada canino (sobre la malla) para ubicar una rampa.");
        }
        void UpdatePick()
        {
            borderBtn.Content = pick == Pick.Border ? "✔ Dibujando el límite (clic en la malla)" : "Dibujar el límite sobre la malla";
            rampBtn.Content = pick == Pick.Ramp ? "✔ Marcando rampas (clic en el canino)" : "Marcar rampas caninas: clic en el canino";
            view.Cursor = pick == Pick.None ? Cursors.Arrow : Cursors.Cross;
        }

        void ViewDown(object sender, MouseButtonEventArgs e)
        {
            if (pick == Pick.None || arch == null || busy) return;
            Point3D p; Vector3D n; DependencyObject o;
            if (!view.Viewport.FindNearest(e.GetPosition(view), out p, out n, out o)) return;
            if (o != archVisual) return;   // solo sobre la arcada
            var v = new NVec((float)p.X, (float)p.Y, (float)p.Z);
            e.Handled = true;
            if (pick == Pick.Border) { border.Add(v); Say("Puntos del límite: " + border.Count + (border.Count < 3 ? " (hacen falta al menos 3; se cierra solo)." : ". La curva se cierra sola.")); }
            else { ramps.Add(v); Say("Rampas marcadas: " + ramps.Count + "."); }
            Marks();
        }

        OcclusalFrame Frame()
        {
            var R = Removal();
            bool lower = splintArch.SelectedIndex == 1;
            NVec[] ap = { NVec.UnitY, -NVec.UnitY, NVec.UnitX, -NVec.UnitX };
            var back = ap[Math.Max(0, hingeDir.SelectedIndex)];
            System.Numerics.Vector3 mn, mx; MeshOps.Bounds(arch ?? antagOriginal, out mn, out mx);
            var center = (mn + mx) / 2;
            return new OcclusalFrame { Up = lower ? R : -R, Anterior = -back, Center = center + back * (float)Num(hingeDist, 90) };
        }

        ArticulatorParams ArtParams()
        {
            return new ArticulatorParams { CondylarAngleDeg = Num(condAngle, 35), BennettDeg = Num(bennett, 12), IntercondylarMm = Math.Max(60, Num(interCond, 100)) };
        }

        /// <summary>Contactos de la férula en céntrica, protrusiva y lateralidades.</summary>
        void AnalyzeExcursions()
        {
            if (splint == null || antagRest == null) { Say("Generá la férula y aplicá la arcada opuesta primero."); return; }
            var fr = Frame(); bool lower = splintArch.SelectedIndex == 1;
            var lines = new List<string> { "Céntrica: " + ContactReport.Text(splint, MeshOps.DistanceMap(splint, antagRest, 3.0)) };
            foreach (var kind in new[] { Excursion.Protrusiva, Excursion.LateralDerecha, Excursion.LateralIzquierda })
            {
                var motion = Articulator.MandibleMotion(fr, ArtParams(), kind, Num(excMm, 3));
                var use = motion;
                if (lower && !System.Numerics.Matrix4x4.Invert(motion, out use)) use = System.Numerics.Matrix4x4.Identity;
                lines.Add(kind + ": " + ContactReport.Text(splint, MeshOps.DistanceMap(splint, MeshOps.Transform(antagRest, use), 3.0)));
            }
            Say(string.Join("\n", lines));
        }

        void ApplyOpening()
        {
            if (antagOriginal == null) { Say("Abrí primero la arcada opuesta."); return; }
            if (arch == null) { Say("Abrí primero la arcada a ferulizar."); return; }
            var R = Removal();
            var fr = Frame();
            var axis = NVec.Cross(-fr.Anterior, R);
            if (axis.Length() < 1e-4f) axis = NVec.UnitX;
            antagRest = MeshOps.OpenAboutHinge(antagOriginal, R * (float)Num(opening, 0), fr.Center, axis, Num(hingeAngle, 0));
            antagNow = antagRest;
            string ex = "";
            int k = excursion.SelectedIndex;
            if (k > 0)
            {
                var kind = k == 1 ? Excursion.Protrusiva : k == 2 ? Excursion.LateralDerecha : k == 3 ? Excursion.LateralIzquierda : Excursion.Apertura;
                var motion = Articulator.MandibleMotion(fr, ArtParams(), kind, Num(excMm, 3));
                bool lower = splintArch.SelectedIndex == 1;
                System.Numerics.Matrix4x4 use = motion;
                if (lower && !System.Numerics.Matrix4x4.Invert(motion, out use)) use = System.Numerics.Matrix4x4.Identity;   // si la férula va en la mandíbula, es ella la que se mueve: el antagonista recibe el movimiento inverso
                antagNow = MeshOps.Transform(antagRest, use);
                ex = " Excursión: " + (string)excursion.SelectedItem + " " + Num(excMm, 3).ToString("0.0") + ".";
            }
            Refresh(false);
            Say("Arcada opuesta movida: apertura " + Num(opening, 0).ToString("0.0") + " mm y giro " + Num(hingeAngle, 0).ToString("0.0") + "°." + ex + " Usá \"Ver en la arcada\" para los contactos. Si querés indentaciones, generá la férula de nuevo.");
        }

        // =====================================================================
        //  Generar
        // =====================================================================
        async void Generate()
        {
            if (arch == null) { Say("Primero abrí la arcada."); return; }
            if (border.Count < 3) { Say("Dibujá el límite de la férula (al menos 3 puntos) en el paso 2."); return; }
            var sp = new SplintParams
            {
                Removal = Removal(), Thickness = Math.Max(0.8, Num(thickness, 2.0)), Gap = Math.Max(0, Num(gap, 0.1)),
                Voxel = Math.Max(0.08, Num(voxel, 0.15)), Cell = Math.Max(0.08, Num(voxel, 0.15)),
                Border = borderKind.SelectedIndex == 1 ? SplintBorder.Recto : SplintBorder.Festoneado,
                Coverage = coverage.SelectedIndex == 1 ? SplintCoverage.PlacaCompleta : SplintCoverage.Herradura,
                BorderOffset = Num(borderOffset, 0), ImprintClearance = Num(imprintGap, 0),
                Occlusal = occlusal.SelectedIndex == 0 ? SplintOcclusal.Plano : occlusal.SelectedIndex == 1 ? SplintOcclusal.PlanoConRampas : occlusal.SelectedIndex <= 3 ? SplintOcclusal.Indentaciones : SplintOcclusal.SeguirAnatomia,
                RampHeight = Math.Max(0.5, Num(rampH, 2.0)), RampLength = Math.Max(2, Num(rampL, 6.0)), RampWidth = Math.Max(2, Num(rampW, 4.5))
            };
            bool dyn = occlusal.SelectedIndex == 3;
            sp.RampPoints.AddRange(ramps);
            if (sp.Occlusal == SplintOcclusal.PlanoConRampas && ramps.Count == 0) { Say("Marcá al menos un canino para las rampas, o elegí otra superficie oclusal."); return; }
            var a = arch; var bd = border.ToList();
            List<TriMesh> ants = null;
            if (sp.Occlusal == SplintOcclusal.Indentaciones && antagRest != null)
            {
                if (dyn) ants = Articulator.SweepAntagonist(antagRest, Frame(), ArtParams(), splintArch.SelectedIndex == 1, Math.Max(0.5, Num(excMm, 3)), 3);
                else ants = new List<TriMesh> { antagNow ?? antagRest };
            }
            try
            {
                busy = true; leftPanel.IsEnabled = false; Mouse.OverrideCursor = Cursors.Wait;
                Say("Generando la férula (puede tardar un rato con mallas grandes)...");
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var res = await Task.Run(() => MeshOps.BuildSplintMulti(a, bd, ants, sp));
                splint = res.Mesh;
                busy = false;
                Refresh(false);
                Say("Férula lista en " + (sw.ElapsedMilliseconds / 1000.0).ToString("0.0") + " s: " + res.Stats + " Volumen " + Math.Abs(res.Stats.Volume).ToString("N0") + " mm³, vóxel " + res.VoxelUsed.ToString("0.00") + " mm. " + res.FitSummary +
                    (res.Warnings.Count > 0 ? " Avisos: " + string.Join(" ", res.Warnings) : "") + " Probala sobre un modelo impreso antes de usarla.");
            }
            catch (Exception ex)
            {
                ErrorLog.Add(ex, "Férulas: generar");
                Say("No se pudo generar la férula: " + ex.Message);
                MessageBox.Show(this, ex.Message, "Generar la férula", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally { busy = false; leftPanel.IsEnabled = true; Mouse.OverrideCursor = null; Refresh(false); }
        }
    }
}
