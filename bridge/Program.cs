using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace DshSolidWorksBridge
{
    internal sealed class BridgeException : Exception
    {
        public Dictionary<string, object> Extra;
        public BridgeException(string message) : base(message) { }
        public BridgeException(string message, object detail) : base(message) { Extra = new Dictionary<string, object>(); Extra["detail"] = detail; }
    }

    internal sealed class Datum
    {
        public double X, Y, Z;
        public double DX, DY, DZ;
        public double AX, AY, AZ;
        public double BX, BY, BZ;
        public bool IsDir;
        public string Name;
        public IMathUtility U;

        public double[] Position()
        {
            if (IsDir) return new double[] { DX, DY, DZ };
            return new double[] { X, Y, Z };
        }

        public IMathPoint PointObject(params double[] offset)
        {
            double x = X, y = Y, z = Z;
            if (offset != null)
            {
                if (offset.Length > 0) x += offset[0];
                if (offset.Length > 1) y += offset[1];
                if (offset.Length > 2) z += offset[2];
            }
            return (IMathPoint)U.CreatePoint(new double[] { x, y, z });
        }

        public IMathVector VectorObject()
        {
            return (IMathVector)U.CreateVector(new double[] { DX, DY, DZ });
        }
    }

    internal sealed class SketchFrame
    {
        public Datum Plane;
        public double[] M;

        public SketchFrame(Datum plane, double[] m)
        {
            if (m == null || m.Length < 12) throw new BridgeException("SOLIDWORKS did not return a valid sketch transform.");
            Plane = plane;
            M = m;
        }

        // Convert a point expressed in the datum plane's local (u,v) coordinates
        // into the active sketch's coordinates. SolidWorks API sketch methods
        // take sketch-space coordinates, which are not model coordinates on the
        // Top/Right planes or on an offset plane.
        public double[] Pt(double u, double v)
        {
            double[] w = Plane.LocalPoint(u, v);
            double x = w[0] * M[0] + w[1] * M[3] + w[2] * M[6] + M[9];
            double y = w[0] * M[1] + w[1] * M[4] + w[2] * M[7] + M[10];
            double z = w[0] * M[2] + w[1] * M[5] + w[2] * M[8] + M[11];
            if (Math.Abs(z) > 1e-6)
                throw new BridgeException("Sketch plane mapping did not land on the active sketch plane (off by " + (Math.Abs(z) * 1000).ToString("0.###", CultureInfo.InvariantCulture) + " mm). The requested plane offset was not applied by SOLIDWORKS.");
            return new double[] { x, y, 0.0 };
        }
    }

    internal static class Program
    {
        private const string BridgeVersion = "1.0.0";
        private static JavaScriptSerializer Json;

        private static int Main()
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            Json = new JavaScriptSerializer();
            Json.MaxJsonLength = int.MaxValue;
            try
            {
                string raw;
                using (var reader = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false)))
                {
                    raw = reader.ReadToEnd();
                }
                if (string.IsNullOrWhiteSpace(raw))
                    throw new BridgeException("No request received on stdin. Supply a JSON object such as {\"command\":\"ping\"}.");
                Dictionary<string, object> input;
                try
                {
                    input = Json.Deserialize<Dictionary<string, object>>(raw.Trim().TrimStart('\ufeff'));
                }
                catch (Exception ex)
                {
                    throw new BridgeException("Invalid JSON request: " + ex.Message);
                }
                if (input == null) throw new BridgeException("The JSON request must be an object.");
                string command = Str(input, "command", "");
                if (command.Length == 0) throw new BridgeException("Missing 'command'. Use ping, list_documents, inspect_document, new_part, add_boss, add_cut, add_fillet, add_chamfer, shell, revolve, save_part, make_drawing, set_view, or close_document.");
                bool launch = Bool(input, "launch", command == "ping");
                ISldWorks app = Connect(launch);
                Dictionary<string, object> result = Dispatch(app, command, input);
                Dictionary<string, object> envelope = new Dictionary<string, object>();
                envelope["ok"] = true;
                envelope["command"] = command;
                envelope["bridge_version"] = BridgeVersion;
                envelope["result"] = result;
                WriteJson(envelope);
                return 0;
            }
            catch (BridgeException ex)
            {
                WriteError(ex.Message, ex.Extra);
                return 1;
            }
            catch (COMException ex)
            {
                Dictionary<string, object> extra = new Dictionary<string, object>();
                extra["hresult"] = "0x" + ex.ErrorCode.ToString("X8");
                WriteError("SOLIDWORKS COM error: " + ex.Message, extra);
                return 1;
            }
            catch (Exception ex)
            {
                Dictionary<string, object> extra = new Dictionary<string, object>();
                extra["exception"] = ex.GetType().FullName;
                extra["detail"] = ex.ToString();
                WriteError(ex.Message, extra);
                return 1;
            }
        }

        private static void WriteJson(object payload)
        {
            byte[] bytes = new UTF8Encoding(false).GetBytes(Json.Serialize(payload));
            using (Stream stdout = Console.OpenStandardOutput())
            {
                stdout.Write(bytes, 0, bytes.Length);
                stdout.Flush();
            }
        }

        private static void WriteError(string message, Dictionary<string, object> extra)
        {
            Dictionary<string, object> envelope = new Dictionary<string, object>();
            envelope["ok"] = false;
            envelope["error"] = message;
            if (extra != null)
            {
                foreach (KeyValuePair<string, object> pair in extra) envelope[pair.Key] = pair.Value;
            }
            WriteJson(envelope);
        }

        private static ISldWorks Connect(bool launch)
        {
            try
            {
                object running = Marshal.GetActiveObject("SldWorks.Application");
                ISldWorks existing = running as ISldWorks;
                if (existing != null) return existing;
            }
            catch (Exception)
            {
                // No registered running instance; launch one if requested.
            }
            if (!launch)
                throw new BridgeException("No running SOLIDWORKS instance was found. Start SOLIDWORKS first, or call ping with launch=true.");
            Type type = Type.GetTypeFromProgID("SldWorks.Application");
            if (type == null)
                throw new BridgeException("SOLIDWORKS is not registered on this computer (ProgID SldWorks.Application not found).");
            object instance = Activator.CreateInstance(type);
            ISldWorks app = instance as ISldWorks;
            if (app == null) throw new BridgeException("Could not create a SOLIDWORKS application object.");
            return app;
        }

        private static Dictionary<string, object> Dispatch(ISldWorks app, string command, Dictionary<string, object> input)
        {
            switch (command)
            {
                case "ping": return CmdPing(app);
                case "list_documents": return CmdListDocuments(app);
                case "inspect_document": return CmdInspect(app, input);
                case "new_part": return CmdNewPart(app, input);
                case "add_boss": return CmdAddBoss(app, input);
                case "add_cut": return CmdAddCut(app, input);
                case "add_fillet": return CmdAddFillet(app, input);
                case "add_chamfer": return CmdAddChamfer(app, input);
                case "shell": return CmdShell(app, input);
                case "revolve": return CmdRevolve(app, input);
                case "save_part": return CmdSavePart(app, input);
                case "make_drawing": return CmdMakeDrawing(app, input);
                case "set_view": return CmdSetView(app, input);
                case "model_view_names": return CmdModelViewNames(app, input);
                case "close_document": return CmdCloseDocument(app, input);
                default:
                    throw new BridgeException("Unknown command '" + command + "'.");
            }
        }

        // ---------------------------------------------------------------------
        // Basic document commands
        // ---------------------------------------------------------------------

        private static Dictionary<string, object> CmdPing(ISldWorks app)
        {
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["product"] = "SOLIDWORKS";
            r["revision"] = SafeString(delegate { return app.RevisionNumber(); });
            r["language"] = SafeString(delegate { return app.GetCurrentLanguage(); });
            r["document_count"] = SafeInt(delegate { return app.GetDocumentCount(); });
            r["active_document"] = ActiveSummary(app);
            r["documents"] = DocumentList(app);
            r["bridge_process_bits"] = IntPtr.Size * 8;
            r["utc"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            return r;
        }

        private static Dictionary<string, object> ActiveSummary(ISldWorks app)
        {
            IModelDoc2 doc = null;
            try { doc = app.ActiveDoc as IModelDoc2; } catch (Exception) { }
            if (doc == null) return null;
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["title"] = SafeString(delegate { return doc.GetTitle(); });
            int type = 0;
            try { type = doc.GetType(); } catch (Exception) { }
            d["type"] = type;
            d["type_name"] = DocTypeName(type);
            d["path"] = SafeString(delegate { return doc.GetPathName(); });
            return d;
        }

        private static List<object> DocumentList(ISldWorks app)
        {
            List<object> list = new List<object>();
            object raw = null;
            try { raw = app.GetDocuments(); } catch (Exception) { return list; }
            object[] docs = AsObjects(raw);
            foreach (object o in docs)
            {
                IModelDoc2 doc = o as IModelDoc2;
                if (doc == null) continue;
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["title"] = SafeString(delegate { return doc.GetTitle(); });
                d["path"] = SafeString(delegate { return doc.GetPathName(); });
                int type = 0;
                try { type = doc.GetType(); } catch (Exception) { }
                d["type"] = type;
                d["type_name"] = DocTypeName(type);
                d["active"] = false;
                list.Add(d);
            }
            return list;
        }

        private static Dictionary<string, object> CmdListDocuments(ISldWorks app)
        {
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["active_document"] = ActiveSummary(app);
            r["documents"] = DocumentList(app);
            return r;
        }

        private static Dictionary<string, object> CmdInspect(ISldWorks app, Dictionary<string, object> input)
        {
            IModelDoc2 doc = ResolveDocument(app, input, true, false);
            return DescribeDocument(app, doc, true);
        }

        private static Dictionary<string, object> DescribeDocument(ISldWorks app, IModelDoc2 doc, bool detailed)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["title"] = SafeString(delegate { return doc.GetTitle(); });
            d["path"] = SafeString(delegate { return doc.GetPathName(); });
            int type = doc.GetType();
            d["type"] = type;
            d["type_name"] = DocTypeName(type);
            int lengthUnit = 0;
            try { lengthUnit = doc.LengthUnit; } catch (Exception) { }
            d["length_unit_enum"] = lengthUnit;
            if (!detailed) return d;

            List<object> features = new List<object>();
            IFeature feat = null;
            try { feat = doc.FirstFeature() as IFeature; } catch (Exception) { }
            int featureCount = 0;
            while (feat != null)
            {
                string ftype = SafeString(delegate { return feat.GetTypeName2(); });
                string fname = SafeString(delegate { return feat.Name; });
                if (ftype != "History" && ftype != "Sensor" && ftype != "DesignBinder" && ftype != "DetailCabinet" && ftype != "SolidBodyFolder" && ftype != "SurfaceBodyFolder" && ftype != "MaterialFolder")
                {
                    if (featureCount < 250)
                    {
                        Dictionary<string, object> f = new Dictionary<string, object>();
                        f["name"] = fname;
                        f["type"] = ftype;
                        features.Add(f);
                    }
                    featureCount++;
                }
                object next = null;
                try { next = feat.GetNextFeature(); } catch (Exception) { }
                feat = next as IFeature;
            }
            d["feature_count"] = featureCount;
            d["features"] = features;

            if (type == 1)
            {
                IPartDoc part = doc as IPartDoc;
                object[] bodies = bodyCount(part);
                d["body_count"] = bodies.Length;
                try
                {
                    object box = part.GetPartBox(true);
                    double[] bb = AsDoubles(box);
                    if (bb != null && bb.Length >= 6)
                    {
                        d["bbox_min_mm"] = new double[] { Round(bb[0] * 1000), Round(bb[1] * 1000), Round(bb[2] * 1000) };
                        d["bbox_max_mm"] = new double[] { Round(bb[3] * 1000), Round(bb[4] * 1000), Round(bb[5] * 1000) };
                        d["bbox_size_mm"] = new double[] { Round((bb[3] - bb[0]) * 1000), Round((bb[4] - bb[1]) * 1000), Round((bb[5] - bb[2]) * 1000) };
                    }
                }
                catch (Exception ex) { d["bbox_error"] = ex.Message; }
            }
            else if (type == 3)
            {
                IDrawingDoc drawing = doc as IDrawingDoc;
                if (drawing != null)
                {
                    d["sheet_count"] = SafeInt(delegate { return drawing.GetSheetCount(); });
                    d["view_count"] = SafeInt(delegate { return drawing.GetViewCount(); });
                    List<object> views = new List<object>();
                    object rawViews = null;
                    try { rawViews = drawing.GetViews(); } catch (Exception) { }
                    foreach (object vo in AsObjects(rawViews))
                    {
                        IView v = vo as IView;
                        if (v == null) continue;
                        views.Add(DescribeView(v, false));
                    }
                    d["views"] = views;
                }
            }
            return d;
        }

        private static object[] bodyCount(IPartDoc part)
        {
            if (part == null) return new object[0];
            try
            {
                object raw = part.GetBodies2((int)swBodyType_e.swSolidBody, true);
                return AsObjects(raw);
            }
            catch (Exception) { return new object[0]; }
        }

        private static Dictionary<string, object> DescribeView(IView v, bool includeDimensions)
        {
            Dictionary<string, object> info = new Dictionary<string, object>();
            info["name"] = SafeString(delegate { return v.Name; });
            info["type"] = SafeInt(delegate { return v.Type; });
            double[] pos = AsDoubles(SafeObject(delegate { return v.Position; }));
            if (pos != null) info["position_mm"] = new double[] { Round(pos[0] * 1000), Round(pos[1] * 1000) };
            info["scale"] = Round(SafeDouble(delegate { return v.ScaleDecimal; }, 0));
            info["uses_sheet_scale"] = SafeInt(delegate { return v.UseSheetScale; }) != 0;
            if (includeDimensions)
            {
                info["dimension_count"] = SafeInt(delegate { return v.GetDimensionCount2(); });
            }
            return info;
        }

        private static Dictionary<string, object> CmdNewPart(ISldWorks app, Dictionary<string, object> input)
        {
            IModelDoc2 active = null;
            try { active = app.ActiveDoc as IModelDoc2; } catch (Exception) { }
            if (active != null && active.GetType() == 1 && Bool(input, "reuse_active", false))
            {
                Dictionary<string, object> same = new Dictionary<string, object>();
                same["created"] = false;
                same["document"] = DescribeDocument(app, active, false);
                same["message"] = "The active document is already a part; reusing it.";
                return same;
            }
            string template = FindPartTemplate(app, Str(input, "template", ""));
            object raw = null;
            try { raw = app.NewDocument(template, 0, 0, 0); } catch (Exception) { raw = null; }
            IModelDoc2 doc = raw as IModelDoc2;
            if (doc == null)
            {
                try { doc = app.NewPart() as IModelDoc2; } catch (Exception) { doc = null; }
            }
            if (doc == null) throw new BridgeException("SOLIDWORKS did not create a new part. Template used: " + template);
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["created"] = true;
            r["template"] = template;
            r["document"] = DescribeDocument(app, doc, false);
            return r;
        }

        private static Dictionary<string, object> CmdCloseDocument(ISldWorks app, Dictionary<string, object> input)
        {
            IModelDoc2 doc = ResolveDocument(app, input, true, false);
            string title = SafeString(delegate { return doc.GetTitle(); });
            string name = Str(input, "target", "active");
            if (name == "active" || name == "new" || name.Length == 0) name = title;
            try { app.CloseDoc(name); } catch (Exception)
            {
                if (name != title) app.CloseDoc(title); else throw;
            }
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["closed"] = true;
            r["document"] = title;
            return r;
        }

        // ---------------------------------------------------------------------
        // Part modeling
        // ---------------------------------------------------------------------

        private static Dictionary<string, object> CmdAddBoss(ISldWorks app, Dictionary<string, object> input)
        {
            IModelDoc2 doc = ResolvePart(app, input, true);
            UnitContext uc = new UnitContext(Str(input, "units", "mm"));
            double depth = uc.ToMeters(ReqDouble(input, "depth"));
            if (depth <= 0) throw new BridgeException("'depth' must be positive.");
            bool reverse = Bool(input, "reverse", false);
            double startOffset = 0;
            if (input.ContainsKey("start_offset")) startOffset = uc.ToMeters(Num(input["start_offset"]));
            IFeatureManager fm = doc.FeatureManager;
            IMathUtility u = (IMathUtility)app.IGetMathUtility();
            Datum plane = AddPlaneDatum(input, app, doc, u, uc);
            bool isBase = Bool(input, "base", false);
            if (!input.ContainsKey("base")) isBase = bodyCount(doc as IPartDoc).Length == 0;
            ISketchManager sk = doc.SketchManager;
            bool oldAdd = sk.AddToDB, oldShow = sk.DisplayWhenAdded;
            IFeature feature = null;
            try
            {
                doc.ClearSelection2(true);
                sk.AddToDB = true;
                sk.DisplayWhenAdded = false;
                SketchFrame frame = BeginSketch(doc, sk, plane);
                string shape = Str(input, "shape", "rectangle").ToLowerInvariant();
                int segments = CreateProfile(sk, shape, input, frame, uc);
                if (segments <= 0) throw new BridgeException("No sketch entities were created. Check the profile parameters.");
                feature = fm.FeatureExtrusion2(true, false, reverse, (int)swEndConditions_e.swEndCondBlind, 0, depth, 0.0,
                    false, false, false, false, 0.0, 0.0, false, false, false, false, !isBase, true, true,
                    (int)swStartConditions_e.swStartSketchPlane, startOffset, false) as IFeature;
            }
            finally
            {
                sk.AddToDB = oldAdd;
                sk.DisplayWhenAdded = oldShow;
            }
            if (feature == null)
            {
                try { if (sk.ActiveSketch != null) sk.InsertSketch(true); } catch (Exception) { }
                throw new BridgeException("Boss extrusion failed. Common causes: a base feature already exists, the sketch is open/invalid, or depth is zero.");
            }
            string actualName = ApplyFeatureName(doc, feature, Str(input, "name", ""));
            doc.EditRebuild3();
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["feature"] = actualName;
            r["operation"] = "boss_extrude";
            r["shape"] = Str(input, "shape", "rectangle").ToLowerInvariant();
            r["depth_mm"] = Round(depth * 1000);
            r["base"] = isBase;
            r["document"] = DescribeDocument(app, doc, false);
            return r;
        }

        private static Dictionary<string, object> CmdAddCut(ISldWorks app, Dictionary<string, object> input)
        {
            IModelDoc2 doc = ResolvePart(app, input, true);
            if (bodyCount(doc as IPartDoc).Length == 0) throw new BridgeException("Cannot cut a part that has no solid body. Add a boss first.");
            UnitContext uc = new UnitContext(Str(input, "units", "mm"));
            string cutType = Str(input, "cut_type", "blind").ToLowerInvariant();
            bool through = cutType == "through" || cutType == "through_all" || cutType == "throughall";
            bool both = cutType == "through_both" || cutType == "through_all_both" || cutType == "throughboth";
            double depth = 0;
            if (!through && !both)
            {
                depth = uc.ToMeters(ReqDouble(input, "depth"));
                if (depth <= 0) throw new BridgeException("'depth' must be positive for a blind cut.");
            }
            bool reverse = Bool(input, "reverse", false);
            bool explicitDirection = input.ContainsKey("reverse");
            bool effectiveReverse = reverse;
            IFeatureManager fm = doc.FeatureManager;
            IMathUtility u = (IMathUtility)app.IGetMathUtility();
            Datum plane = AddPlaneDatum(input, app, doc, u, uc);
            ISketchManager sk = doc.SketchManager;
            bool oldAdd = sk.AddToDB, oldShow = sk.DisplayWhenAdded;
            IFeature feature = null;
            try
            {
                doc.ClearSelection2(true);
                sk.AddToDB = true;
                sk.DisplayWhenAdded = false;
                SketchFrame frame = BeginSketch(doc, sk, plane);
                string shape = Str(input, "shape", "rectangle").ToLowerInvariant();
                int segments = CreateProfile(sk, shape, input, frame, uc);
                if (segments <= 0) throw new BridgeException("No sketch entities were created for the cut. Check the profile parameters.");
                int targetEnd = (through || both)
                    ? (both ? (int)swEndConditions_e.swEndCondThroughAllBoth : (int)swEndConditions_e.swEndCondThroughAll)
                    : (int)swEndConditions_e.swEndCondBlind;
                for (int attempt = 0; attempt < 2 && feature == null; attempt++)
                {
                    effectiveReverse = attempt == 0 ? reverse : !reverse;
                    feature = fm.FeatureCut4(true, false, effectiveReverse, targetEnd, 0, depth, 0.0, false, false, false, false, 0.0, 0.0,
                        false, false, false, false, false, true, true, false, true, false, (int)swStartConditions_e.swStartSketchPlane, 0.0, false, false) as IFeature;
                    // If the caller did not force a direction, a cut that points away from
                    // the material fails; retry into the body automatically.
                    if (feature != null || explicitDirection) break;
                }
            }
            finally
            {
                sk.AddToDB = oldAdd;
                sk.DisplayWhenAdded = oldShow;
            }
            if (feature == null)
            {
                try { if (sk.ActiveSketch != null) sk.InsertSketch(true); } catch (Exception) { }
                throw new BridgeException("Cut extrusion failed. Check the sketch position/depth and direction; use reverse=true to cut in the opposite direction.");
            }
            string actualName = ApplyFeatureName(doc, feature, Str(input, "name", ""));
            doc.EditRebuild3();
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["feature"] = actualName;
            r["operation"] = "cut_extrude";
            r["shape"] = Str(input, "shape", "rectangle").ToLowerInvariant();
            r["cut_type"] = both ? "through_both" : (through ? "through" : "blind");
            if (!through && !both) r["depth_mm"] = Round(depth * 1000);
            r["reverse"] = effectiveReverse;
            r["document"] = DescribeDocument(app, doc, false);
            return r;
        }

        private static SketchFrame BeginSketch(IModelDoc2 doc, ISketchManager sk, Datum plane)
        {
            // Recover from a previous failed attempt that left a sketch open. InsertSketch
            // toggles sketch mode, so this closes the stale sketch before we open a fresh one.
            try { if (sk.ActiveSketch != null) sk.InsertSketch(true); } catch (Exception) { }
            doc.ClearSelection2(true);
            bool selected = false;
            string planeName = string.IsNullOrEmpty(plane.Name) ? "Front" : plane.Name;
            try { selected = doc.Extension.SelectByID2(planeName, "PLANE", 0, 0, 0, false, 0, null, 0); }
            catch (Exception) { selected = false; }
            if (!selected)
            {
                IFeature pf = FindReferencePlane(doc, planeName);
                if (pf != null) selected = pf.Select2(false, 0);
            }
            if (!selected) throw new BridgeException("Could not select reference plane '" + planeName + "' for sketching.");
            sk.InsertSketch(true);
            ISketch active = sk.ActiveSketch;
            if (active == null) throw new BridgeException("SOLIDWORKS did not open a sketch on plane '" + planeName + "'.");
            double[] m = AsDoubles(active.ModelToSketchTransform.ArrayData);
            return new SketchFrame(plane, m);
        }

        private static int CreateProfile(ISketchManager sk, string shape, Dictionary<string, object> input, SketchFrame plane, UnitContext uc)
        {
            if (shape == "circle" || shape == "hole")
            {
                double cx = GetLocalNum(input, "cx", "center_x", 0) * uc.Factor;
                double cy = GetLocalNum(input, "cy", "center_y", 0) * uc.Factor;
                double radius;
                if (input.ContainsKey("radius")) radius = Num(input["radius"]) * uc.Factor;
                else radius = ReqDouble(input, "diameter") * uc.Factor / 2.0;
                if (radius <= 0) throw new BridgeException("Circle radius/diameter must be positive.");
                double[] c = plane.Pt(cx, cy);
                double[] p = plane.Pt(cx + radius, cy);
                SketchSegment seg = sk.CreateCircle(c[0], c[1], c[2], p[0], p[1], p[2]);
                return seg == null ? 0 : 1;
            }
            if (shape == "slot" || shape == "obround")
            {
                double length = ReqDouble(input, "length") * uc.Factor;
                double width = ReqDouble(input, "width") * uc.Factor;
                if (length <= width || width <= 0) throw new BridgeException("Slot 'length' must be greater than 'width' and positive.");
                double cx = GetLocalNum(input, "cx", "center_x", 0) * uc.Factor;
                double cy = GetLocalNum(input, "cy", "center_y", 0) * uc.Factor;
                double r = width / 2.0;
                double halfStraight = (length - width) / 2.0;
                double[] a = plane.Pt(cx - halfStraight, cy);
                double[] b = plane.Pt(cx + halfStraight, cy);
                double[] ar = plane.Pt(cx - halfStraight + r, cy);
                double[] br = plane.Pt(cx + halfStraight + r, cy);
                int count = 0;
                IfNotNull(sk.CreateCircle(a[0], a[1], a[2], ar[0], ar[1], ar[2]), ref count);
                IfNotNull(sk.CreateCircle(b[0], b[1], b[2], br[0], br[1], br[2]), ref count);
                IfNotNull(AddSegment(sk, plane, cx - halfStraight, cy + r, cx + halfStraight, cy + r), ref count);
                IfNotNull(AddSegment(sk, plane, cx - halfStraight, cy - r, cx + halfStraight, cy - r), ref count);
                return count > 0 ? 4 : 0;
            }
            if (shape == "polygon")
            {
                int sides = (int)Num(Get(input, "sides", 6));
                if (sides < 3 || sides > 64) throw new BridgeException("Polygon 'sides' must be from 3 to 64.");
                double cx = GetLocalNum(input, "cx", "center_x", 0) * uc.Factor;
                double cy = GetLocalNum(input, "cy", "center_y", 0) * uc.Factor;
                double radius;
                if (input.ContainsKey("radius")) radius = Num(input["radius"]) * uc.Factor;
                else if (input.ContainsKey("across_flats")) radius = Num(input["across_flats"]) * uc.Factor / 2.0;
                else if (input.ContainsKey("across_corners")) radius = Num(input["across_corners"]) * uc.Factor / 2.0;
                else radius = ReqDouble(input, "diameter") * uc.Factor / 2.0;
                if (radius <= 0) throw new BridgeException("Polygon radius/diameter must be positive.");
                double[] c = plane.Pt(cx, cy);
                double[] p = plane.Pt(cx + radius, cy);
                object poly = sk.CreatePolygon(c[0], c[1], c[2], p[0], p[1], p[2], sides, true);
                return poly == null ? 0 : sides;
            }
            // Rectangle / square (default)
            double widthVal, heightVal;
            if (shape == "square" && input.ContainsKey("side") && !input.ContainsKey("width") && !input.ContainsKey("height"))
            {
                widthVal = heightVal = Num(input["side"]);
            }
            else
            {
                widthVal = ReqDouble(input, "width");
                heightVal = input.ContainsKey("height") ? ReqDouble(input, "height") : widthVal;
            }
            if (widthVal <= 0 || heightVal <= 0) throw new BridgeException("Rectangle width and height must be positive.");
            double w = widthVal * uc.Factor, h = heightVal * uc.Factor;
            double rectCx = GetLocalNum(input, "cx", "center_x", 0) * uc.Factor;
            double rectCy = GetLocalNum(input, "cy", "center_y", 0) * uc.Factor;
            double[] c1 = plane.Pt(rectCx - w / 2.0, rectCy - h / 2.0);
            double[] c2 = plane.Pt(rectCx + w / 2.0, rectCy + h / 2.0);
            object rect = sk.CreateCornerRectangle(c1[0], c1[1], c1[2], c2[0], c2[1], c2[2]);
            if (rect == null) return 0;
            return 4;
        }

        private static SketchSegment AddSegment(ISketchManager sk, SketchFrame plane, double u1, double v1, double u2, double v2)
        {
            double[] a = plane.Pt(u1, v1);
            double[] b = plane.Pt(u2, v2);
            return sk.CreateLine(a[0], a[1], a[2], b[0], b[1], b[2]);
        }

        private static void IfNotNull(object value, ref int count)
        {
            if (value != null) count++;
        }

        private static Dictionary<string, object> CmdRevolve(ISldWorks app, Dictionary<string, object> input)
        {
            IModelDoc2 doc = ResolvePart(app, input, true);
            UnitContext uc = new UnitContext(Str(input, "units", "mm"));
            IFeatureManager fm = doc.FeatureManager;
            IMathUtility u = (IMathUtility)app.IGetMathUtility();
            Datum plane = AddPlaneDatum(input, app, doc, u, uc);
            double angleDeg = input.ContainsKey("angle") ? Num(input["angle"]) : (input.ContainsKey("angle_deg") ? Num(input["angle_deg"]) : 360.0);
            if (angleDeg <= 0 || angleDeg > 360) throw new BridgeException("Revolve angle must be greater than 0 and at most 360 degrees.");
            double angle = angleDeg * Math.PI / 180.0;
            bool reverse = Bool(input, "reverse", false);
            bool isBase = Bool(input, "base", false);
            if (!input.ContainsKey("base")) isBase = bodyCount(doc as IPartDoc).Length == 0;

            // Revolve axis in the plane's local (u,v) coordinates.
            double u0 = 0, v0 = 0, du = 0, dv = 1;
            object rawAxis = Get(input, "axis", null);
            if (rawAxis is string)
            {
                string s = ((string)rawAxis).Trim().ToLowerInvariant();
                if (s == "horizontal" || s == "x" || s == "u" || s == "xaxis" || s == "x-axis") { du = 1; dv = 0; }
                else if (s == "vertical" || s == "y" || s == "v" || s == "yaxis" || s == "y-axis" || s == "center" || s == "centerline") { du = 0; dv = 1; }
                else throw new BridgeException("Unsupported axis '" + s + "'. Use 'vertical', 'horizontal', or an axis object such as {\"ref\":\"dir\",\"dir\":[0,1,0]} or {\"ref\":\"local\",\"dir\":\"vertical\",\"at\":0}.");
            }
            else if (rawAxis is Dictionary<string, object>)
            {
                Dictionary<string, object> ax = (Dictionary<string, object>)rawAxis;
                string refName = Str(ax, "ref", "local").Trim().ToLowerInvariant();
                if (refName == "local" || refName == "sketch" || refName == "centerline" || refName == "vertical" || refName == "horizontal")
                {
                    string dir = Str(ax, "dir", (refName == "horizontal" ? "horizontal" : "vertical")).Trim().ToLowerInvariant();
                    if (dir == "horizontal" || dir == "x" || dir == "u") { du = 1; dv = 0; }
                    else if (dir == "vertical" || dir == "y" || dir == "v") { du = 0; dv = 1; }
                    else
                    {
                        double[] loc = AsDoubles(Get(ax, "dir", null));
                        if (loc == null || loc.Length != 2) throw new BridgeException("A local revolve axis needs dir='vertical', dir='horizontal', or a 2D vector [du,dv].");
                        du = loc[0]; dv = loc[1];
                    }
                    double dl = Math.Sqrt(du * du + dv * dv);
                    if (dl < 1e-12) throw new BridgeException("Revolve axis direction cannot be zero.");
                    du /= dl; dv /= dl;
                    if (ax.ContainsKey("at"))
                    {
                        double at = Num(ax["at"]) * uc.Factor;
                        u0 = -dv * at; v0 = du * at;
                    }
                    if (ax.ContainsKey("u")) u0 = Num(ax["u"]) * uc.Factor;
                    if (ax.ContainsKey("v")) v0 = Num(ax["v"]) * uc.Factor;
                }
                else
                {
                    Datum axis = ResolveDatum(app, doc, u, ax, uc, "axis", false);
                    double dotn = axis.DX * plane.DX + axis.DY * plane.DY + axis.DZ * plane.DZ;
                    double px = axis.DX - dotn * plane.DX, py = axis.DY - dotn * plane.DY, pz = axis.DZ - dotn * plane.DZ;
                    du = px * plane.AX + py * plane.AY + pz * plane.AZ;
                    dv = px * plane.BX + py * plane.BY + pz * plane.BZ;
                    double dl = Math.Sqrt(du * du + dv * dv);
                    if (dl < 1e-6) throw new BridgeException("The revolve axis direction is perpendicular to the sketch plane and cannot lie in it. Use a direction parallel to the plane.");
                    du /= dl; dv /= dl;
                    double qx = axis.IsDir ? 0 : axis.X, qy = axis.IsDir ? 0 : axis.Y, qz = axis.IsDir ? 0 : axis.Z;
                    double w = (qx - plane.X) * plane.DX + (qy - plane.Y) * plane.DY + (qz - plane.Z) * plane.DZ;
                    qx -= w * plane.DX; qy -= w * plane.DY; qz -= w * plane.DZ;
                    u0 = (qx - plane.X) * plane.AX + (qy - plane.Y) * plane.AY + (qz - plane.Z) * plane.AZ;
                    v0 = (qx - plane.X) * plane.BX + (qy - plane.Y) * plane.BY + (qz - plane.Z) * plane.BZ;
                }
            }
            else if (rawAxis != null) throw new BridgeException("Axis must be a string such as 'vertical'/'horizontal' or an axis object.");

            ISketchManager sk = doc.SketchManager;
            bool oldAdd = sk.AddToDB, oldShow = sk.DisplayWhenAdded;
            IFeature feature = null;
            try
            {
                doc.ClearSelection2(true);
                sk.AddToDB = true;
                sk.DisplayWhenAdded = false;
                SketchFrame frame = BeginSketch(doc, sk, plane);
                int segs = CreateProfile(sk, Str(input, "shape", "rectangle").ToLowerInvariant(), input, frame, uc);
                if (segs <= 0) throw new BridgeException("No sketch entities were created for the revolve.");
                doc.ClearSelection2(true);
                double halfLen = 1.0; // 1 m: sufficiently long for typical parts
                double[] a = frame.Pt(u0 - du * halfLen, v0 - dv * halfLen);
                double[] b = frame.Pt(u0 + du * halfLen, v0 + dv * halfLen);
                SketchSegment centerLine = sk.CreateCenterLine(a[0], a[1], a[2], b[0], b[1], b[2]);
                if (centerLine == null) throw new BridgeException("Could not create the revolve centerline in the sketch.");
                centerLine.ConstructionGeometry = true;
                doc.ClearSelection2(true);
                if (!centerLine.Select4(false, null)) throw new BridgeException("Could not select the revolve centerline.");
                // FeatureRevolve2 uses the selected centerline as the revolution axis.
                feature = fm.FeatureRevolve2(true, true, false, false, reverse, false, 0, 0, angle, 0.0,
                    false, false, 0.0, 0.0, 0, 0.0, 0.0, !isBase, true, true) as IFeature;
            }
            finally
            {
                sk.AddToDB = oldAdd;
                sk.DisplayWhenAdded = oldShow;
            }
            if (feature == null)
            {
                try { if (sk.ActiveSketch != null) sk.InsertSketch(true); } catch (Exception) { }
                throw new BridgeException("Revolve failed. Use a closed profile that does not cross the axis. The default axis is the plane's local vertical centerline; use axis={'ref':'local','dir':'vertical','at':distance_from_plane_origin} to move it sideways.");
            }
            string actualName = ApplyFeatureName(doc, feature, Str(input, "name", ""));
            doc.EditRebuild3();
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["feature"] = actualName;
            r["operation"] = "revolve";
            r["angle_deg"] = angleDeg;
            r["document"] = DescribeDocument(app, doc, false);
            return r;
        }

        private static Dictionary<string, object> CmdAddFillet(ISldWorks app, Dictionary<string, object> input)
        {
            IModelDoc2 doc = ResolvePart(app, input, true);
            UnitContext uc = new UnitContext(Str(input, "units", "mm"));
            double radius = uc.ToMeters(ReqDouble(input, "radius"));
            if (radius <= 0) throw new BridgeException("Fillet radius must be positive.");
            List<IEdge> edges = SelectEdges(app, doc, input);
            IFeatureManager fm = doc.FeatureManager;
            object raw = null;
            try
            {
                raw = fm.FeatureFillet3((int)swFeatureFilletOptions_e.swFeatureFilletUniformRadius | (int)swFeatureFilletOptions_e.swFeatureFilletPropagate,
                    radius, 0.0, 0.0, (int)swFeatureFilletType_e.swFeatureFilletType_Simple, 0, 0, null, null, null, null, null, null, null);
            }
            catch (Exception ex)
            {
                throw new BridgeException("Fillet call failed: " + ex.Message);
            }
            IFeature feature = raw as IFeature;
            if (feature == null) throw new BridgeException("Fillet failed. Check the selected edge index/indices and the radius. Edge count available: " + CountEdges(doc).ToString());
            string actualName = ApplyFeatureName(doc, feature, Str(input, "name", ""));
            doc.EditRebuild3();
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["feature"] = actualName;
            r["operation"] = "fillet";
            r["radius_mm"] = Round(radius * 1000);
            r["selected_edges"] = Str(input, "edges", "1");
            r["document"] = DescribeDocument(app, doc, false);
            return r;
        }

        private static Dictionary<string, object> CmdAddChamfer(ISldWorks app, Dictionary<string, object> input)
        {
            IModelDoc2 doc = ResolvePart(app, input, true);
            UnitContext uc = new UnitContext(Str(input, "units", "mm"));
            double dist = uc.ToMeters(ReqDouble(input, "distance"));
            if (dist <= 0) throw new BridgeException("Chamfer distance must be positive.");
            string type = Str(input, "chamfer_type", "equal").ToLowerInvariant();
            List<IEdge> edges = SelectEdges(app, doc, input);
            IFeatureManager fm = doc.FeatureManager;
            IFeature feature = null;
            if (type == "angle" || type == "distance_angle")
            {
                double angleDeg = input.ContainsKey("angle") ? Num(input["angle"]) : 45.0;
                if (angleDeg <= 0 || angleDeg >= 180) throw new BridgeException("Chamfer angle must be between 0 and 180 degrees.");
                feature = fm.InsertFeatureChamfer(1, (int)swChamferType_e.swChamferAngleDistance, dist, angleDeg * Math.PI / 180.0, 0.0, 0.0, 0.0, 0.0);
            }
            else if (type == "two_distances" || type == "distance_distance")
            {
                double other = uc.ToMeters(input.ContainsKey("other_distance") ? ReqDouble(input, "other_distance") : ReqDouble(input, "distance"));
                feature = fm.InsertFeatureChamfer(1, (int)swChamferType_e.swChamferDistanceDistance, dist, 0.0, other, 0.0, 0.0, 0.0);
            }
            else
            {
                feature = fm.InsertFeatureChamfer(1, (int)swChamferType_e.swChamferEqualDistance, dist, 0.0, dist, 0.0, 0.0, 0.0);
                if (feature == null)
                {
                    doc.ClearSelection2(true);
                    SelectEdges(app, doc, input);
                    feature = fm.InsertFeatureChamfer(1, (int)swChamferType_e.swChamferAngleDistance, dist, 45.0 * Math.PI / 180.0, 0.0, 0.0, 0.0, 0.0);
                }
            }
            if (feature == null) throw new BridgeException("Chamfer failed. Check the selected edges and dimensions. Edge count available: " + CountEdges(doc).ToString());
            string actualName = ApplyFeatureName(doc, feature, Str(input, "name", ""));
            doc.EditRebuild3();
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["feature"] = actualName;
            r["operation"] = "chamfer";
            r["distance_mm"] = Round(dist * 1000);
            r["chamfer_type"] = type;
            r["document"] = DescribeDocument(app, doc, false);
            return r;
        }

        private static Dictionary<string, object> CmdShell(ISldWorks app, Dictionary<string, object> input)
        {
            IModelDoc2 doc = ResolvePart(app, input, true);
            UnitContext uc = new UnitContext(Str(input, "units", "mm"));
            double thickness = uc.ToMeters(ReqDouble(input, "thickness"));
            if (thickness <= 0) throw new BridgeException("Shell thickness must be positive.");
            bool outward = Bool(input, "outward", false);
            doc.ClearSelection2(true);
            string previousName = "";
            try { IFeature prev = doc.FeatureByPositionReverse(0) as IFeature; if (prev != null) previousName = prev.Name; } catch (Exception) { }
            try { doc.InsertFeatureShell(thickness, outward); }
            catch (Exception ex) { throw new BridgeException("Shell call failed: " + ex.Message); }
            IFeature feature = doc.FeatureByPositionReverse(0) as IFeature;
            if (feature == null || (previousName.Length > 0 && feature.Name == previousName))
                throw new BridgeException("Shell failed. Ensure the part has a solid body and the wall thickness is smaller than the body dimensions.");
            string actualName = ApplyFeatureName(doc, feature, Str(input, "name", ""));
            doc.EditRebuild3();
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["feature"] = actualName;
            r["operation"] = "shell";
            r["thickness_mm"] = Round(thickness * 1000);
            r["outward"] = outward;
            r["document"] = DescribeDocument(app, doc, false);
            return r;
        }

        private static List<IEdge> SelectEdges(ISldWorks app, IModelDoc2 doc, Dictionary<string, object> input)
        {
            List<IEdge> all = new List<IEdge>();
            object[] bodies = bodyCount(doc as IPartDoc);
            foreach (object bo in bodies)
            {
                IBody2 body = bo as IBody2;
                if (body == null) continue;
                object rawEdges = null;
                try { rawEdges = body.GetEdges(); } catch (Exception) { }
                foreach (object eo in AsObjects(rawEdges))
                {
                    IEdge edge = eo as IEdge;
                    if (edge != null) all.Add(edge);
                }
            }
            if (all.Count == 0) throw new BridgeException("No edges are available in the current part.");
            object selector = Get(input, "edges", null);
            if (selector == null) selector = Get(input, "edge", null);
            if (selector == null) selector = 1;
            List<int> wanted = new List<int>();
            string s = selector as string;
            if (s != null && s.Trim().ToLowerInvariant() == "all")
            {
                for (int j = 1; j <= all.Count; j++) wanted.Add(j);
            }
            else
            {
                foreach (object o in AsObjects(selector))
                {
                    int idx = (int)Num(o);
                    if (idx >= 1 && idx <= all.Count) wanted.Add(idx);
                }
                if (wanted.Count == 0 && selector is string)
                {
                    foreach (string piece in ((string)selector).Split(new char[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        int parsed;
                        if (int.TryParse(piece.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)) wanted.Add(parsed);
                    }
                }
            }
            if (wanted.Count == 0) throw new BridgeException("Specify at least one edge index (1-based), e.g. edges=[1,2], edges='all', or omit to use edge 1. Available edges: " + all.Count.ToString());
            List<IEdge> selected = new List<IEdge>();
            foreach (int idx in wanted)
            {
                if (idx < 1 || idx > all.Count) throw new BridgeException("Edge index " + idx.ToString() + " is out of range. This part has " + all.Count.ToString() + " edges (1-based).");
                selected.Add(all[idx - 1]);
            }
            doc.ClearSelection2(true);
            try
            {
                ISelectionMgr selectionManager = (ISelectionMgr)doc.SelectionManager;
                SelectData sd = selectionManager.CreateSelectData();
                foreach (IEdge edge in selected)
                {
                    IEntity entity = edge as IEntity;
                    if (entity == null) throw new BridgeException("Could not access an edge as an IEntity.");
                    bool ok = entity.Select4(true, sd);
                    if (!ok) throw new BridgeException("SOLIDWORKS refused to select an edge. The edge may be hidden or invalid.");
                }
            }
            catch (BridgeException) { throw; }
            catch (Exception ex) { throw new BridgeException("Could not select edges: " + ex.Message); }
            return selected;
        }

        private static int CountEdges(IModelDoc2 doc)
        {
            int count = 0;
            foreach (object bo in bodyCount(doc as IPartDoc))
            {
                IBody2 body = bo as IBody2;
                if (body == null) continue;
                try { count += AsObjects(body.GetEdges()).Length; } catch (Exception) { }
            }
            return count;
        }

        // ---------------------------------------------------------------------
        // Save and reveal
        // ---------------------------------------------------------------------

        private static Dictionary<string, object> CmdSavePart(ISldWorks app, Dictionary<string, object> input)
        {
            IModelDoc2 doc = ResolveDocument(app, input, true, false);
            if (doc.GetType() != 1) throw new BridgeException("save_part only saves native SOLIDWORKS part documents.");
            string current = SafeString(delegate { return doc.GetPathName(); });
            string path = Str(input, "path", "");
            if (path.Length == 0) path = current;
            if (path.Length == 0) throw new BridgeException("No saved path exists for this part yet. Provide 'path' (for example path='parts/bracket.sldprt').");
            string full = FullPath(path);
            if (string.IsNullOrEmpty(Path.GetExtension(full))) full += ".sldprt";
            EnsureDirectory(full);
            int err = doc.SaveAs3(full, (int)swSaveAsVersion_e.swSaveAsCurrentVersion, (int)swSaveAsOptions_e.swSaveAsOptions_Silent);
            if (err != 0 && !File.Exists(full)) throw new BridgeException("Saving the part failed (SOLIDWORKS error code " + err.ToString() + "). Check the path and file permissions.", new { path = full, code = err });
            if (!File.Exists(full)) throw new BridgeException("SOLIDWORKS reported no error, but the file was not written: " + full);
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["path"] = full;
            r["title"] = SafeString(delegate { return doc.GetTitle(); });
            r["file_bytes"] = new FileInfo(full).Length;
            r["document"] = DescribeDocument(app, doc, false);
            return r;
        }

        private static Dictionary<string, object> CmdSetView(ISldWorks app, Dictionary<string, object> input)
        {
            IModelDoc2 doc = ResolveDocument(app, input, true, false);
            string view = Str(input, "view", "front").ToLowerInvariant();
            if (view == "isometric") view = "iso";
            List<string> modelViewNames = new List<string>();
            try
            {
                foreach (object vo in AsObjects(doc.GetModelViewNames()))
                    if (vo != null) modelViewNames.Add(Convert.ToString(vo, CultureInfo.InvariantCulture));
            }
            catch (Exception) { }
            List<string> namedCandidates = DrawingModelViewCandidates(view, modelViewNames);
            if (namedCandidates.Count == 0) throw new BridgeException("Unknown view '" + view + "'. Use front, back, top, bottom, left, right, or iso.");
            doc.ClearSelection2(true);
            foreach (string named in namedCandidates)
            {
                try { doc.ShowNamedView2(named, -1); } catch (Exception) { }
            }
            doc.ViewZoomtofit2();
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["view"] = view;
            r["title"] = SafeString(delegate { return doc.GetTitle(); });
            r["document"] = DescribeDocument(app, doc, false);
            return r;
        }

        private static Dictionary<string, object> CmdModelViewNames(ISldWorks app, Dictionary<string, object> input)
        {
            IModelDoc2 doc = ResolveDocument(app, input, true, true);
            List<object> names = new List<object>();
            object raw = null;
            try { raw = doc.GetModelViewNames(); } catch (Exception) { raw = null; }
            foreach (object o in AsObjects(raw)) names.Add(Convert.ToString(o, CultureInfo.InvariantCulture));
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["title"] = SafeString(delegate { return doc.GetTitle(); });
            r["names"] = names;
            return r;
        }

        // ---------------------------------------------------------------------
        // Drawing creation
        // ---------------------------------------------------------------------

        private static Dictionary<string, object> CmdMakeDrawing(ISldWorks app, Dictionary<string, object> input)
        {
            IModelDoc2 model = ResolveDocument(app, input, true, true);
            if (model == null) throw new BridgeException("No source part is active. Create/open a part, save it, then call make_drawing.");
            if (model.GetType() != 1) throw new BridgeException("make_drawing needs a part as its source model. Pass target with the part name.");
            string modelPath = SafeString(delegate { return model.GetPathName(); });
            if (string.IsNullOrEmpty(modelPath) || !File.Exists(modelPath))
                throw new BridgeException("The source part has not been saved. Call save_part first, then make_drawing.");
            string paper = Str(input, "paper", "A4").Trim().ToUpperInvariant();
            string orientation = Str(input, "orientation", "").ToLowerInvariant();
            if (paper == "A4P" || paper == "A4V" || paper == "A4PORTRAIT") { paper = "A4"; orientation = "portrait"; }
            if (paper.Length == 0) paper = "A4";
            if (!new List<string> { "A0", "A1", "A2", "A3", "A4" }.Contains(paper))
                throw new BridgeException("Unsupported paper size '" + paper + "'. Use A0-A4 (or A4P for portrait A4).");
            if (orientation.Length == 0) orientation = "landscape";
            if (orientation != "landscape" && orientation != "portrait")
                throw new BridgeException("Orientation must be 'landscape' or 'portrait'.");
            string template = FindDrawingTemplate(app, paper, orientation, Str(input, "template", ""));
            string tmpName = "dsh_drawing_" + Guid.NewGuid().ToString("N");
            object rawDoc = null;
            try { rawDoc = app.NewDocument(template, 0, 0, 0); } catch (Exception) { rawDoc = null; }
            IModelDoc2 newDoc = rawDoc as IModelDoc2;
            if (newDoc == null) throw new BridgeException("SOLIDWORKS could not create a drawing from template: " + template);
            IDrawingDoc drawing = newDoc as IDrawingDoc;
            if (drawing == null) throw new BridgeException("The drawing template did not produce a drawing document: " + template);
            // Keep all technical output in ASCII where possible; Chinese paths are supported by SOLIDWORKS.
            List<object> warnings = new List<object>();
            List<string> requestedViews = ParseViewList(input);
            double[] paperMm = PaperSizeMm(paper, orientation);
            double pageW = paperMm[0] / 1000.0, pageH = paperMm[1] / 1000.0;
            int count = requestedViews.Count;
            newDoc.ClearSelection2(true);
            // Create each requested view explicitly at deterministic page positions.
            List<string> modelViewNames = new List<string>();
            try
            {
                foreach (object vo in AsObjects(model.GetModelViewNames()))
                    if (vo != null) modelViewNames.Add(Convert.ToString(vo, CultureInfo.InvariantCulture));
            }
            catch (Exception) { }
            for (int i = 0; i < requestedViews.Count; i++)
            {
                string requested = requestedViews[i].Trim().ToLowerInvariant();
                List<string> candidates = DrawingModelViewCandidates(requested, modelViewNames);
                if (candidates.Count == 0) throw new BridgeException("Unknown drawing view '" + requested + "'. Use front, back, top, bottom, left, right, or iso.");
                double[] pos = DefaultViewPosition(requested, i, count, pageW, pageH);
                IView created = null;
                foreach (string star in candidates)
                {
                    try { created = drawing.CreateDrawViewFromModelView3(modelPath, star, pos[0], pos[1], 0); } catch (Exception) { created = null; }
                    if (created != null) break;
                }
                if (created == null) throw new BridgeException("SOLIDWORKS could not create drawing view '" + requested + "' (tried " + string.Join(", ", candidates.ToArray()) + "). Check that the part is saved, has a visible solid body, and the drawing template is valid.");
            }
            bool dims = Bool(input, "include_dimensions", false);
            if (dims)
            {
                try
                {
                    newDoc.ClearSelection2(true);
                    drawing.InsertModelDimensions((int)swInsertAnnotation_e.swInsertDimensionsMarkedForDrawing | (int)swInsertAnnotation_e.swInsertDimensionsNotMarkedForDrawing);
                }
                catch (Exception ex) { warnings.Add("Model dimensions were not inserted: " + ex.Message); }
            }
            try { newDoc.ForceRebuild3(false); } catch (Exception) { }
            try { newDoc.ViewZoomtofit2(); } catch (Exception) { }

            string drawingPath = Str(input, "drawing_path", "");
            if (drawingPath.Length == 0) drawingPath = Str(input, "output", "");
            if (drawingPath.Length == 0)
            {
                string dir = Path.GetDirectoryName(modelPath);
                drawingPath = Path.Combine(dir, Path.GetFileNameWithoutExtension(modelPath) + ".slddrw");
            }
            drawingPath = FullPath(drawingPath);
            if (string.IsNullOrEmpty(Path.GetExtension(drawingPath))) drawingPath += ".slddrw";
            EnsureDirectory(drawingPath);
            int saveErr = newDoc.SaveAs3(drawingPath, (int)swSaveAsVersion_e.swSaveAsCurrentVersion, (int)swSaveAsOptions_e.swSaveAsOptions_Silent);
            if (!File.Exists(drawingPath)) throw new BridgeException("Saving the drawing failed (SOLIDWORKS error code " + saveErr.ToString() + "): " + drawingPath);

            string baseDir = Path.GetDirectoryName(drawingPath);
            string stem = Path.GetFileNameWithoutExtension(drawingPath);
            Dictionary<string, object> exports = new Dictionary<string, object>();
            bool exportPng = Bool(input, "export_png", true);
            bool exportPdf = Bool(input, "export_pdf", false);
            if (exportPng)
            {
                string pngPath = Str(input, "png_path", "");
                if (pngPath.Length == 0) pngPath = Path.Combine(baseDir, stem + ".png");
                pngPath = FullPath(pngPath);
                if (string.IsNullOrEmpty(Path.GetExtension(pngPath))) pngPath += ".png";
                EnsureDirectory(pngPath);
                int width = (int)Num(Get(input, "png_width", 1600));
                int height = (int)Num(Get(input, "png_height", 1100));
                if (width < 200 || height < 150 || width > 8000 || height > 8000) throw new BridgeException("PNG dimensions must be between 200x150 and 8000x8000 pixels.");
                ExportDrawingPng(newDoc, pngPath, width, height);
                exports["png_path"] = pngPath;
                exports["png_bytes"] = new FileInfo(pngPath).Length;
                exports["png_size_px"] = new object[] { width, height };
            }
            if (exportPdf)
            {
                string pdfPath = Str(input, "pdf_path", "");
                if (pdfPath.Length == 0) pdfPath = Path.Combine(baseDir, stem + ".pdf");
                pdfPath = FullPath(pdfPath);
                if (string.IsNullOrEmpty(Path.GetExtension(pdfPath))) pdfPath += ".pdf";
                EnsureDirectory(pdfPath);
                ExportDrawingPdf(newDoc, pdfPath);
                exports["pdf_path"] = pdfPath;
                exports["pdf_bytes"] = new FileInfo(pdfPath).Length;
            }
            List<object> viewInfo = new List<object>();
            IView currentView = null;
            try { currentView = drawing.GetFirstView() as IView; } catch (Exception) { currentView = null; }
            int guard = 0;
            while (currentView != null && guard++ < 100)
            {
                viewInfo.Add(DescribeView(currentView, dims));
                try { currentView = currentView.GetNextView() as IView; } catch (Exception) { currentView = null; }
            }
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["drawing_path"] = drawingPath;
            r["drawing_bytes"] = new FileInfo(drawingPath).Length;
            r["template"] = template;
            r["paper"] = paper;
            r["orientation"] = orientation;
            r["views"] = viewInfo;
            r["warnings"] = warnings;
            r["exports"] = exports;
            r["document"] = DescribeDocument(app, newDoc, false);
            return r;
        }

        private static void ExportDrawingPng(IModelDoc2 doc, string pngPath, int width, int height)
        {
            string tempBmp = Path.Combine(Path.GetTempPath(), "dsh_sw_" + Guid.NewGuid().ToString("N") + ".bmp");
            try
            {
                doc.ViewZoomtofit2();
                bool saved = false;
                try { saved = doc.SaveBMP(tempBmp, width, height); } catch (Exception) { saved = false; }
                if (saved && File.Exists(tempBmp))
                {
                    using (Bitmap bmp = new Bitmap(tempBmp))
                    {
                        bmp.Save(pngPath, ImageFormat.Png);
                    }
                    return;
                }
            }
            finally
            {
                try { if (File.Exists(tempBmp)) File.Delete(tempBmp); } catch (Exception) { }
            }
            // Fallback: SolidWorks can sometimes export PNG directly with Save As copy.
            int errs = 0, warns = 0;
            bool ok = false;
            try
            {
                ok = doc.Extension.SaveAs3(pngPath, 0, (int)swSaveAsOptions_e.swSaveAsOptions_Silent | (int)swSaveAsOptions_e.swSaveAsOptions_Copy, null, null, ref errs, ref warns);
            }
            catch (Exception) { ok = false; }
            if (!ok || !File.Exists(pngPath)) throw new BridgeException("PNG rendering failed (SaveBMP and SaveAs3 fallback both failed). The native drawing was saved successfully.");
        }

        private static void ExportDrawingPdf(IModelDoc2 doc, string pdfPath)
        {
            int errs = 0, warns = 0;
            bool ok = false;
            try
            {
                ok = doc.Extension.SaveAs3(pdfPath, 0, (int)swSaveAsOptions_e.swSaveAsOptions_Silent | (int)swSaveAsOptions_e.swSaveAsOptions_Copy, null, null, ref errs, ref warns);
            }
            catch (Exception ex) { throw new BridgeException("PDF export call failed: " + ex.Message); }
            if (!ok || !File.Exists(pdfPath)) throw new BridgeException("PDF export failed (error code " + errs.ToString() + "). The native drawing was saved successfully.");
        }

        private static List<string> ParseViewList(Dictionary<string, object> input)
        {
            List<string> views = new List<string>();
            object raw = Get(input, "views", null);
            if (raw == null) raw = "*Front,*Top,*Right,*Isometric";
            if (raw is string)
            {
                string s = ((string)raw).Trim();
                if (s.StartsWith("*") && s.Contains(",")) s = s.TrimStart('*');
                foreach (string p in s.Split(new char[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string v = p.Trim().TrimStart('*');
                    if (v.Length > 0) views.Add(v);
                }
            }
            else
            {
                foreach (object o in AsObjects(raw)) if (o != null) views.Add(Convert.ToString(o, CultureInfo.InvariantCulture));
            }
            if (views.Count == 0) throw new BridgeException("At least one drawing view is required.");
            if (views.Count > 6) throw new BridgeException("At most 6 drawing views are supported per sheet.");
            return views;
        }

        private static List<string> DrawingModelViewCandidates(string view, List<string> available)
        {
            string[] localized;
            switch (view)
            {
                case "front": localized = new string[] { "*前视", "*Front" }; break;
                case "back": localized = new string[] { "*后视", "*Back" }; break;
                case "top": localized = new string[] { "*上视", "*Top" }; break;
                case "bottom": localized = new string[] { "*下视", "*Bottom" }; break;
                case "left": localized = new string[] { "*左视", "*Left" }; break;
                case "right": localized = new string[] { "*右视", "*Right" }; break;
                case "iso":
                case "isometric": localized = new string[] { "*等轴测", "*Isometric" }; break;
                case "trimetric": localized = new string[] { "*左右二等角轴测", "*Trimetric" }; break;
                case "dimetric": localized = new string[] { "*上下二等角轴测", "*Dimetric" }; break;
                default: return new List<string>();
            }
            List<string> result = new List<string>();
            if (available != null)
                foreach (string name in localized)
                    if (available.Contains(name) && !result.Contains(name)) result.Add(name);
            foreach (string name in localized)
                if (!result.Contains(name)) result.Add(name);
            return result;
        }

        private static string ViewNameForPart(string view)
        {
            switch (view)
            {
                case "front": return "*Front";
                case "back": return "*Back";
                case "top": return "*Top";
                case "bottom": return "*Bottom";
                case "left": return "*Left";
                case "right": return "*Right";
                case "iso":
                case "isometric": return "*Isometric";
                default: return null;
            }
        }

        private static double[] DefaultViewPosition(string view, int index, int count, double pageW, double pageH)
        {
            if (count == 1) return new double[] { pageW * 0.5, pageH * 0.5 };
            bool landscape = pageW >= pageH;
            if (landscape)
            {
                // Three orthographic positions and one isometric in the upper right.
                if (count == 2)
                {
                    if (index == 0) return new double[] { pageW * 0.30, pageH * 0.52 };
                    return new double[] { pageW * 0.70, pageH * 0.52 };
                }
                if (view == "front") return new double[] { pageW * 0.26, pageH * 0.64 };
                if (view == "top") return new double[] { pageW * 0.26, pageH * 0.40 };
                if (view == "right") return new double[] { pageW * 0.60, pageH * 0.64 };
                if (view == "left") return new double[] { pageW * 0.10, pageH * 0.64 };
                if (view == "bottom") return new double[] { pageW * 0.26, pageH * 0.10 };
                if (view == "back") return new double[] { pageW * 0.10, pageH * 0.40 };
                return new double[] { pageW * 0.78, pageH * 0.62 };
            }
            if (view == "front") return new double[] { pageW * 0.50, pageH * 0.69 };
            if (view == "top") return new double[] { pageW * 0.50, pageH * 0.39 };
            if (view == "right") return new double[] { pageW * 0.78, pageH * 0.69 };
            if (view == "left") return new double[] { pageW * 0.22, pageH * 0.69 };
            if (view == "bottom") return new double[] { pageW * 0.50, pageH * 0.14 };
            if (view == "back") return new double[] { pageW * 0.78, pageH * 0.39 };
            return new double[] { pageW * 0.75, pageH * 0.16 };
        }

        private static double[] PaperSizeMm(string paper, string orientation)
        {
            double w, h;
            switch (paper)
            {
                case "A0": w = 1189; h = 841; break;
                case "A1": w = 841; h = 594; break;
                case "A2": w = 594; h = 420; break;
                case "A3": w = 420; h = 297; break;
                default: w = 297; h = 210; break;
            }
            if (orientation == "portrait") return new double[] { h, w };
            return new double[] { w, h };
        }

        private static int PaperEnum(string paper)
        {
            switch (paper)
            {
                case "A0": return (int)swDwgPaperSizes_e.swDwgPaperA0size;
                case "A1": return (int)swDwgPaperSizes_e.swDwgPaperA1size;
                case "A2": return (int)swDwgPaperSizes_e.swDwgPaperA2size;
                case "A3": return (int)swDwgPaperSizes_e.swDwgPaperA3size;
                default: return (int)swDwgPaperSizes_e.swDwgPaperA4size;
            }
        }

        // ---------------------------------------------------------------------
        // Templates
        // ---------------------------------------------------------------------

        private static List<string> TemplateDirectories(ISldWorks app, string partTemplate)
        {
            List<string> dirs = new List<string>();
            try
            {
                string pd = System.Environment.GetFolderPath(System.Environment.SpecialFolder.CommonApplicationData);
                string root = Path.Combine(pd, "SOLIDWORKS");
                if (Directory.Exists(root))
                {
                    string[] swDirs = Directory.GetDirectories(root);
                    Array.Sort(swDirs);
                    Array.Reverse(swDirs);
                    foreach (string d in swDirs)
                    {
                        string candidate = Path.Combine(d, "templates");
                        if (Directory.Exists(candidate) && !dirs.Contains(candidate)) dirs.Add(candidate);
                    }
                }
            }
            catch (Exception) { }
            try
            {
                if (!string.IsNullOrEmpty(partTemplate))
                {
                    string d = Path.GetDirectoryName(partTemplate);
                    if (!string.IsNullOrEmpty(d) && Directory.Exists(d) && !dirs.Contains(d)) dirs.Add(d);
                }
                string prefDir = app.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplatePart);
                if (!string.IsNullOrEmpty(prefDir))
                {
                    string d = Path.GetDirectoryName(prefDir);
                    if (!string.IsNullOrEmpty(d) && Directory.Exists(d) && !dirs.Contains(d)) dirs.Add(d);
                }
            }
            catch (Exception) { }
            return dirs;
        }

        private static string FindPartTemplate(ISldWorks app, string explicitTemplate)
        {
            if (!string.IsNullOrEmpty(explicitTemplate))
            {
                string p = FullPath(explicitTemplate);
                if (!File.Exists(p)) throw new BridgeException("Part template not found: " + p);
                return p;
            }
            string pref = "";
            try { pref = app.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplatePart); } catch (Exception) { }
            if (!string.IsNullOrEmpty(pref) && File.Exists(pref)) return pref;
            foreach (string dir in TemplateDirectories(app, pref))
            {
                foreach (string name in new string[] { "gb_part.prtdot", "part.prtdot", "Part.prtdot" })
                {
                    string p = Path.Combine(dir, name);
                    if (File.Exists(p)) return p;
                }
                try
                {
                    string[] files = Directory.GetFiles(dir, "*.prtdot");
                    if (files.Length > 0) return files[0];
                }
                catch (Exception) { }
            }
            throw new BridgeException("No part template was found. Provide template_path with a valid .prtdot file, or check your SOLIDWORKS default template setting.");
        }

        private static string FindDrawingTemplate(ISldWorks app, string paper, string orientation, string explicitTemplate)
        {
            if (!string.IsNullOrEmpty(explicitTemplate))
            {
                string p = FullPath(explicitTemplate);
                if (!File.Exists(p)) throw new BridgeException("Drawing template not found: " + p);
                return p;
            }
            string pref = "";
            try { pref = app.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplatePart); } catch (Exception) { }
            string code = paper.ToLowerInvariant();
            List<string> names = new List<string>();
            string stem = orientation == "portrait" ? "gb_" + code + "p" : "gb_" + code;
            names.Add(stem + ".drwdot");
            names.Add((orientation == "portrait" ? code + "p" : code) + ".drwdot");
            names.Add((orientation == "portrait" ? "GB_" + paper + "P" : "GB_" + paper) + ".drwdot");
            foreach (string dir in TemplateDirectories(app, pref))
            {
                foreach (string name in names)
                {
                    string p = Path.Combine(dir, name);
                    if (File.Exists(p)) return p;
                }
                try
                {
                    string[] files = Directory.GetFiles(dir, "*.drwdot");
                    foreach (string f in files)
                    {
                        string baseName = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                        if (orientation == "portrait" && baseName == code + "p") return f;
                        if (orientation == "portrait" && baseName == "gb_" + code + "p") return f;
                        if (baseName == "gb_" + code || baseName == code) return f;
                    }
                }
                catch (Exception) { }
            }
            throw new BridgeException("No " + paper + " " + orientation + " drawing template was found. Provide template_path to a valid .drwdot file.");
        }

        // ---------------------------------------------------------------------
        // Geometry / datum helpers
        // ---------------------------------------------------------------------

        private static Datum AddPlaneDatum(Dictionary<string, object> input, ISldWorks app, IModelDoc2 doc, IMathUtility u, UnitContext uc)
        {
            object raw = Get(input, "plane", null);
            Dictionary<string, object> spec;
            if (raw == null) spec = new Dictionary<string, object>();
            else
            {
                spec = raw as Dictionary<string, object>;
                if (spec == null)
                {
                    spec = new Dictionary<string, object>();
                    spec["ref"] = Convert.ToString(raw, CultureInfo.InvariantCulture);
                }
            }
            if (!spec.ContainsKey("ref") && Get(input, "offset", null) != null)
                spec["ref"] = "front";
            if (Get(input, "offset", null) != null)
            {
                spec = CloneMap(spec);
                spec["offset"] = Get(input, "offset", null);
            }
            return ResolveDatum(app, doc, u, spec, uc, "plane", true);
        }

        private static Datum ResolveDatum(ISldWorks app, IModelDoc2 doc, IMathUtility u, Dictionary<string, object> spec, UnitContext uc, string role, bool allowPlaneNames)
        {
            if (spec == null) spec = new Dictionary<string, object>();
            string r = Str(spec, "ref", spec.ContainsKey("x") || spec.ContainsKey("y") || spec.ContainsKey("z") ? "point" : (role == "axis" ? "center" : "front"));
            string lower = r.Trim().ToLowerInvariant();
            Datum d = new Datum();
            d.U = u;
            d.AX = 1; d.AY = 0; d.AZ = 0; d.BX = 0; d.BY = 1; d.BZ = 0;
            if (lower.StartsWith("plane:")) { r = r.Trim().Substring(6).Trim(); lower = "namedplane"; allowPlaneNames = true; }
            if (lower == "point")
            {
                if (!spec.ContainsKey("x") || !spec.ContainsKey("y") || !spec.ContainsKey("z")) throw new BridgeException("A point datum needs x, y and z.");
                d.X = Num(spec["x"]) * uc.Factor; d.Y = Num(spec["y"]) * uc.Factor; d.Z = Num(spec["z"]) * uc.Factor;
                d.DX = 0; d.DY = 0; d.DZ = 1; d.IsDir = false;
                return WithBasis(d, d.X, d.Y, d.Z, d.DX, d.DY, d.DZ);
            }
            if (lower == "origin" || lower == "center")
            {
                double ox = 0, oy = 0, oz = 0;
                object c = Get(spec, "center", null);
                if (c != null)
                {
                    double[] cc = AsDoubles(c);
                    if (cc == null || cc.Length != 3) throw new BridgeException("'center' must be [x,y,z].");
                    ox = cc[0] * uc.Factor; oy = cc[1] * uc.Factor; oz = cc[2] * uc.Factor;
                }
                d.X = ox; d.Y = oy; d.Z = oz;
                string n = Str(spec, "normal", "z").ToLowerInvariant();
                if (n == "x") { d.DX = 1; d.DY = 0; d.DZ = 0; }
                else if (n == "y") { d.DX = 0; d.DY = 1; d.DZ = 0; }
                else if (n == "z") { d.DX = 0; d.DY = 0; d.DZ = 1; }
                else
                {
                    double[] nv = ParseVector(spec, "normal");
                    d.DX = nv[0]; d.DY = nv[1]; d.DZ = nv[2];
                }
                Normalize(ref d.DX, ref d.DY, ref d.DZ);
                d.IsDir = false;
                return WithBasis(d, d.X, d.Y, d.Z, d.DX, d.DY, d.DZ);
            }
            if (lower == "u" || lower == "xaxis" || lower == "x" || lower == "dir" || lower == "direction" || lower == "axis" || lower == "vector")
            {
                double[] v = ParseVector(spec, "dir");
                if (v == null)
                {
                    if (lower == "x" || lower == "xaxis") v = new double[] { 1, 0, 0 };
                    else if (lower == "dir" || lower == "direction" || lower == "axis" || lower == "vector") v = ParseVector(spec, "vector");
                }
                if (v == null) throw new BridgeException("A direction datum needs 'dir': [x,y,z] or one of x/y/z.");
                d.DX = v[0]; d.DY = v[1]; d.DZ = v[2]; Normalize(ref d.DX, ref d.DY, ref d.DZ);
                d.X = d.Y = d.Z = 0; d.IsDir = true;
                return d;
            }
            if (lower == "edge")
            {
                string edgeRef = r.Trim().Substring(4).Trim();
                int idx;
                if (!int.TryParse(edgeRef, NumberStyles.Integer, CultureInfo.InvariantCulture, out idx) || idx < 1)
                    throw new BridgeException("An edge datum must look like ref='edge:3' (1-based edge index).");
                List<IEdge> edges = AllEdges(doc);
                if (idx > edges.Count) throw new BridgeException("Edge index " + idx.ToString() + " is out of range. This part has " + edges.Count.ToString() + " edges.");
                IEdge edge = edges[idx - 1];
                object rawV = edge.GetStartVertex();
                IVertex sv = rawV as IVertex;
                double[] sp = sv != null ? AsDoubles(sv.GetPoint()) : null;
                object rawE = edge.GetEndVertex();
                IVertex ev = rawE as IVertex;
                double[] ep = ev != null ? AsDoubles(ev.GetPoint()) : null;
                if (sp == null || ep == null || sp.Length < 3 || ep.Length < 3)
                {
                    // Closed circular edges: find the center from the curve parameters.
                    IEdge circular = edge;
                    object curveObj = circular.GetCurve();
                    ICurve curve = curveObj as ICurve;
                    double[] cp = curve != null ? AsDoubles(curve.GetEllipseParams()) : null;
                    if (cp != null && cp.Length >= 3) { sp = cp; ep = new double[] { cp[0] + 1, cp[1], cp[2] }; }
                }
                if (sp == null || ep == null) throw new BridgeException("Could not determine the endpoints of edge " + idx.ToString() + ".");
                d.X = sp[0]; d.Y = sp[1]; d.Z = sp[2];
                d.DX = ep[0] - sp[0]; d.DY = ep[1] - sp[1]; d.DZ = ep[2] - sp[2];
                double len = Math.Sqrt(d.DX * d.DX + d.DY * d.DY + d.DZ * d.DZ);
                if (len < 1e-12)
                {
                    IEdge circular = edge;
                    object curveObj = circular.GetCurve();
                    ICurve curve = curveObj as ICurve;
                    if (curve != null && curve.IsCircle()) { d.DX = 0; d.DY = 0; d.DZ = 1; }
                    else throw new BridgeException("Edge " + idx.ToString() + " has no usable linear direction. Use a linear edge or supply 'axis': {'ref':'center','vector':[x,y,z]}.");
                }
                Normalize(ref d.DX, ref d.DY, ref d.DZ);
                d.IsDir = false;
                return WithBasis(d, d.X, d.Y, d.Z, d.DX, d.DY, d.DZ);
            }
            if (lower == "namedplane" || allowPlaneNames || lower == "front" || lower == "top" || lower == "right")
            {
                string planeName = r;
                if (lower == "front") planeName = "Front";
                else if (lower == "top") planeName = "Top";
                else if (lower == "right") planeName = "Right";
                else if (lower == "namedplane") planeName = r;
                if (lower == "center" || lower == "origin") { planeName = "Front"; lower = "front"; }
                return RefPlaneDatum(app, doc, u, planeName, spec, uc, role);
            }
            if (allowPlaneNames)
            {
                // Any other non-empty ref is treated as a named reference plane.
                return RefPlaneDatum(app, doc, u, r, spec, uc, role);
            }
            throw new BridgeException("Could not interpret " + role + " datum 'ref': " + r);
        }

        private static Datum RefPlaneDatum(ISldWorks app, IModelDoc2 doc, IMathUtility u, string requestedName, Dictionary<string, object> spec, UnitContext uc, string role)
        {
            IFeature feat = FindReferencePlane(doc, requestedName);
            if (feat == null) throw new BridgeException("Reference plane '" + requestedName + "' was not found. Available planes: " + ListPlanes(doc));
            double offset = 0;
            if (Get(spec, "offset", null) != null) offset = Num(spec["offset"]) * uc.Factor;
            if (Math.Abs(offset) > 1e-12)
            {
                doc.ClearSelection2(true);
                bool sel = false;
                try { sel = doc.Extension.SelectByID2(feat.Name, "PLANE", 0, 0, 0, false, 0, null, 0); }
                catch (Exception) { sel = false; }
                if (!sel)
                {
                    try { sel = feat.Select2(false, 0); } catch (Exception) { sel = false; }
                }
                if (!sel) throw new BridgeException("Could not select reference plane '" + feat.Name + "' to create an offset plane.");
                int constraint = 8; // swRefPlaneReferenceConstraint_Distance
                double dist = offset;
                if (dist < 0) { dist = -dist; constraint |= 256; } // swRefPlaneReferenceConstraint_OptionFlip
                IFeature created = null;
                try { created = doc.FeatureManager.InsertRefPlane(constraint, dist, 0, 0, 0, 0) as IFeature; }
                catch (Exception ex) { throw new BridgeException("Could not create an offset reference plane from '" + feat.Name + "': " + ex.Message); }
                doc.ClearSelection2(true);
                if (created == null) throw new BridgeException("SOLIDWORKS did not create an offset reference plane from '" + feat.Name + "'.");
                feat = created;
            }
            IRefPlane rp = feat.GetSpecificFeature2() as IRefPlane;
            if (rp == null) throw new BridgeException("Could not read geometry of reference plane '" + feat.Name + "'.");
            double[] m = AsDoubles(rp.Transform.ArrayData);
            if (m == null || m.Length < 16) throw new BridgeException("Could not read the transform of reference plane '" + feat.Name + "'.");
            // SolidWorks MathTransform.ArrayData stores a row-major rotation (the images of
            // local X, Y and Z in the first three rows) followed by the translation at 9..11.
            double x1 = m[0], x2 = m[1], x3 = m[2];
            double y1 = m[3], y2 = m[4], y3 = m[5];
            double z1 = m[6], z2 = m[7], z3 = m[8];
            double ox = m[9], oy = m[10], oz = m[11];
            Datum d = new Datum();
            d.U = u;
            d.X = ox; d.Y = oy; d.Z = oz;
            d.DX = z1; d.DY = z2; d.DZ = z3;
            d.AX = x1; d.AY = x2; d.AZ = x3;
            d.BX = y1; d.BY = y2; d.BZ = y3;
            d.IsDir = false;
            d.Name = feat.Name;
            // Apply optional in-plane shift (center) as u*X + v*Y.
            object c = Get(spec, "center", null);
            if (c != null)
            {
                double[] uv = AsDoubles(c);
                if (uv == null || uv.Length != 2) throw new BridgeException("'center' on a plane must be [u,v] in the sketch plane's local coordinates.");
                d.X += (uv[0] * uc.Factor) * x1 + (uv[1] * uc.Factor) * y1;
                d.Y += (uv[0] * uc.Factor) * x2 + (uv[1] * uc.Factor) * y2;
                d.Z += (uv[0] * uc.Factor) * x3 + (uv[1] * uc.Factor) * y3;
            }
            return d;
        }

        private static IFeature FindReferencePlane(IModelDoc2 doc, string requestedName)
        {
            IFeature feat = doc.FirstFeature() as IFeature;
            IFeature firstPlane = null;
            while (feat != null)
            {
                string type = "";
                string name = "";
                try { type = feat.GetTypeName2(); name = feat.Name; } catch (Exception) { }
                if (type == "RefPlane")
                {
                    if (firstPlane == null) firstPlane = feat;
                    if (name == requestedName) return feat;
                    string baseName = name;
                    string reqBase = requestedName;
                    if (string.Equals(baseName, reqBase, StringComparison.OrdinalIgnoreCase)) return feat;
                    // Match a localized plane by index when the default English names are used.
                    if (string.Equals(reqBase + " Plane", name, StringComparison.OrdinalIgnoreCase)) return feat;
                }
                feat = feat.GetNextFeature() as IFeature;
            }
            // Default aliases (English) may fail on localized installations. Use creation order.
            string lower = requestedName.ToLowerInvariant();
            if (lower == "front" || lower == "前视基准面" || lower == "top" || lower == "上视基准面" || lower == "right" || lower == "右视基准面")
            {
                int idx = lower == "front" || lower == "前视基准面" ? 1 : (lower == "top" || lower == "上视基准面" ? 2 : 3);
                int seen = 0;
                feat = doc.FirstFeature() as IFeature;
                while (feat != null)
                {
                    string type = "";
                    try { type = feat.GetTypeName2(); } catch (Exception) { }
                    if (type == "RefPlane")
                    {
                        seen++;
                        if (seen == idx) return feat;
                    }
                    feat = feat.GetNextFeature() as IFeature;
                }
            }
            return null;
        }

        private static string ListPlanes(IModelDoc2 doc)
        {
            List<string> names = new List<string>();
            IFeature feat = doc.FirstFeature() as IFeature;
            while (feat != null)
            {
                try { if (feat.GetTypeName2() == "RefPlane") names.Add(feat.Name); } catch (Exception) { }
                try { feat = feat.GetNextFeature() as IFeature; } catch (Exception) { feat = null; }
            }
            if (names.Count == 0) return "(none)";
            return String.Join(", ", names.ToArray());
        }

        private static List<IEdge> AllEdges(IModelDoc2 doc)
        {
            List<IEdge> list = new List<IEdge>();
            foreach (object bo in bodyCount(doc as IPartDoc))
            {
                IBody2 b = bo as IBody2;
                if (b == null) continue;
                object raw = null;
                try { raw = b.GetEdges(); } catch (Exception) { }
                foreach (object eo in AsObjects(raw))
                {
                    IEdge e = eo as IEdge;
                    if (e != null) list.Add(e);
                }
            }
            return list;
        }

        private static Datum WithBasis(Datum d, double px, double py, double pz, double nx, double ny, double nz)
        {
            if (Math.Abs(nz) >= Math.Abs(nx) && Math.Abs(nz) >= Math.Abs(ny))
            {
                d.AX = 1; d.AY = 0; d.AZ = 0;
                d.BX = ny * 0 - nz * 0; d.BX = 0; d.BY = 0; d.BZ = 0;
                // Y = N x X
                d.BX = ny * 0 - nz * 0; // computed directly below
            }
            double[] xa = new double[3];
            if (Math.Abs(nz) >= Math.Abs(nx) && Math.Abs(nz) >= Math.Abs(ny))
            {
                xa[0] = 1; xa[1] = 0; xa[2] = 0;
            }
            else if (Math.Abs(ny) >= Math.Abs(nx))
            {
                xa[0] = 1; xa[1] = 0; xa[2] = 0;
            }
            else
            {
                xa[0] = 0; xa[1] = 1; xa[2] = 0;
            }
            // Make x orthogonal to n.
            double dot = xa[0] * nx + xa[1] * ny + xa[2] * nz;
            xa[0] -= dot * nx; xa[1] -= dot * ny; xa[2] -= dot * nz;
            Normalize(ref xa[0], ref xa[1], ref xa[2]);
            // y = n x x
            double[] ya = new double[] { ny * xa[2] - nz * xa[1], nz * xa[0] - nx * xa[2], nx * xa[1] - ny * xa[0] };
            Normalize(ref ya[0], ref ya[1], ref ya[2]);
            d.AX = xa[0]; d.AY = xa[1]; d.AZ = xa[2];
            d.BX = ya[0]; d.BY = ya[1]; d.BZ = ya[2];
            return d;
        }

        // ---------------------------------------------------------------------
        // Small helpers
        // ---------------------------------------------------------------------

        private static IModelDoc2 ResolveDocument(ISldWorks app, Dictionary<string, object> input, bool allowActive, bool preferPart)
        {
            string target = Str(input, "target", "active");
            if (target.Length == 0) target = "active";
            if (target.ToLowerInvariant() == "active")
            {
                if (!allowActive) return null;
                IModelDoc2 active = null;
                try { active = app.ActiveDoc as IModelDoc2; } catch (Exception) { }
                if (active == null) throw new BridgeException("No active SOLIDWORKS document. Create one with new_part first.");
                if (preferPart && active.GetType() != 1)
                {
                    // Fall back to the first open part when the active document is a drawing.
                    object[] docs = AsObjects(SafeObject(delegate { return app.GetDocuments(); }));
                    foreach (object o in docs)
                    {
                        IModelDoc2 d = o as IModelDoc2;
                        if (d != null && d.GetType() == 1) return d;
                    }
                }
                return active;
            }
            string tl = target.Trim();
            object[] allDocs = AsObjects(SafeObject(delegate { return app.GetDocuments(); }));
            foreach (object o in allDocs)
            {
                IModelDoc2 d = o as IModelDoc2;
                if (d == null) continue;
                string title = SafeString(delegate { return d.GetTitle(); });
                string path = SafeString(delegate { return d.GetPathName(); });
                string file = "";
                try { if (!string.IsNullOrEmpty(path)) file = Path.GetFileName(path); } catch (Exception) { }
                if (string.Equals(title, tl, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(path, tl, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(file, tl, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(Path.GetFileNameWithoutExtension(file), tl, StringComparison.OrdinalIgnoreCase) ||
                    (preferPart && d.GetType() == 1 && (SafeString(delegate { return d.GetTitle(); }) == "零件1" && tl == "零件1")))
                    return d;
            }
            throw new BridgeException("No open document matches target '" + target + "'. Open documents: " + OpenDocumentNames(app));
        }

        private static IModelDoc2 ResolvePart(ISldWorks app, Dictionary<string, object> input, bool allowActive)
        {
            IModelDoc2 doc = ResolveDocument(app, input, allowActive, false);
            if (doc == null) throw new BridgeException("No active document. Use new_part first.");
            if (doc.GetType() != 1) throw new BridgeException("This operation needs a part document, but the active/selected document is " + DocTypeName(doc.GetType()) + ".");
            return doc;
        }

        private static string OpenDocumentNames(ISldWorks app)
        {
            List<string> names = new List<string>();
            foreach (object o in AsObjects(SafeObject(delegate { return app.GetDocuments(); })))
            {
                IModelDoc2 d = o as IModelDoc2;
                if (d != null) names.Add(SafeString(delegate { return d.GetTitle(); }));
            }
            return names.Count == 0 ? "(none)" : String.Join(", ", names.ToArray());
        }

        private static string ApplyFeatureName(IModelDoc2 doc, IFeature feature, string requested)
        {
            string actual = SafeString(delegate { return feature.Name; });
            if (string.IsNullOrEmpty(requested)) return actual;
            string finalName = UniqueFeatureName(doc, requested, actual);
            if (finalName != actual)
            {
                try { feature.Name = finalName; } catch (Exception) { }
                actual = SafeString(delegate { return feature.Name; });
            }
            return actual;
        }

        private static string UniqueFeatureName(IModelDoc2 doc, string requested, string fallback)
        {
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            IFeature f = doc.FirstFeature() as IFeature;
            while (f != null)
            {
                try { string n = f.Name; if (!string.IsNullOrEmpty(n)) names.Add(n); } catch (Exception) { }
                try { f = f.GetNextFeature() as IFeature; } catch (Exception) { f = null; }
            }
            string baseName = string.IsNullOrEmpty(requested) ? fallback : requested;
            if (!names.Contains(baseName)) return baseName;
            int i = 2;
            while (names.Contains(baseName + "_" + i.ToString())) i++;
            return baseName + "_" + i.ToString();
        }

        private static string DocTypeName(int t)
        {
            switch (t)
            {
                case 1: return "part";
                case 2: return "assembly";
                case 3: return "drawing";
                default: return "document(" + t.ToString() + ")";
            }
        }

        private static Dictionary<string, object> MakeCenterSpec()
        {
            Dictionary<string, object> s = new Dictionary<string, object>();
            s["ref"] = "center";
            return s;
        }

        private static Dictionary<string, object> CloneMap(Dictionary<string, object> m)
        {
            Dictionary<string, object> c = new Dictionary<string, object>();
            foreach (KeyValuePair<string, object> p in m) c[p.Key] = p.Value;
            return c;
        }

        private static object Get(Dictionary<string, object> d, string key, object def)
        {
            if (d == null) return def;
            object v;
            if (d.TryGetValue(key, out v) && v != null) return v;
            return def;
        }

        private static string Str(Dictionary<string, object> d, string key, string def)
        {
            object v = Get(d, key, null);
            if (v == null) return def;
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        private static bool Bool(Dictionary<string, object> d, string key, bool def)
        {
            object v = Get(d, key, null);
            if (v == null) return def;
            if (v is bool) return (bool)v;
            string s = Convert.ToString(v, CultureInfo.InvariantCulture).ToLowerInvariant();
            return s == "true" || s == "1" || s == "yes";
        }

        private static double Num(object v)
        {
            if (v == null) throw new BridgeException("Expected a number but found null.");
            if (v is double) return (double)v;
            if (v is float) return (double)(float)v;
            if (v is decimal) return (double)(decimal)v;
            if (v is int) return (int)v;
            if (v is long) return (long)v;
            if (v is string)
            {
                double d;
                if (double.TryParse((string)v, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out d)) return d;
            }
            throw new BridgeException("Expected a number but got '" + Convert.ToString(v, CultureInfo.InvariantCulture) + "'.");
        }

        private static double ReqDouble(Dictionary<string, object> d, string key)
        {
            if (!d.ContainsKey(key) || d[key] == null) throw new BridgeException("Missing required numeric parameter '" + key + "'.");
            return Num(d[key]);
        }

        private static double GetLocalNum(Dictionary<string, object> d, string key, string alias, double def)
        {
            if (d.ContainsKey(key) && d[key] != null) return Num(d[key]);
            if (d.ContainsKey(alias) && d[alias] != null) return Num(d[alias]);
            return def;
        }

        private static double[] ParseVector(Dictionary<string, object> spec, string key)
        {
            object v = Get(spec, key, null);
            if (v == null) return null;
            if (v is string)
            {
                string s = ((string)v).Trim().ToLowerInvariant();
                if (s == "x") return new double[] { 1, 0, 0 };
                if (s == "y") return new double[] { 0, 1, 0 };
                if (s == "z") return new double[] { 0, 0, 1 };
            }
            double[] a = AsDoubles(v);
            if (a == null || a.Length != 3) throw new BridgeException("'" + key + "' must be [x,y,z] or one of 'x', 'y', 'z'.");
            return a;
        }

        private static object[] AsObjects(object raw)
        {
            if (raw == null) return new object[0];
            object[] direct = raw as object[];
            if (direct != null) return direct;
            double[] dd = raw as double[];
            if (dd != null) { object[] r = new object[dd.Length]; for (int i = 0; i < dd.Length; i++) r[i] = dd[i]; return r; }
            int[] ii = raw as int[];
            if (ii != null) { object[] r = new object[ii.Length]; for (int i = 0; i < ii.Length; i++) r[i] = ii[i]; return r; }
            IEnumerable en = raw as IEnumerable;
            if (en == null) return new object[] { raw };
            List<object> list = new List<object>();
            foreach (object o in en) list.Add(o);
            return list.ToArray();
        }

        private static double[] AsDoubles(object raw)
        {
            if (raw == null) return null;
            double[] d = raw as double[];
            if (d != null) return d;
            object[] os = raw as object[];
            if (os == null)
            {
                IEnumerable en = raw as IEnumerable;
                if (en == null || raw is string) return null;
                List<double> vals = new List<double>();
                foreach (object o in en)
                {
                    try { vals.Add(Num(o)); } catch (Exception) { return null; }
                }
                return vals.ToArray();
            }
            double[] result = new double[os.Length];
            for (int i = 0; i < os.Length; i++)
            {
                if (os[i] is double) result[i] = (double)os[i];
                else if (os[i] is int) result[i] = (int)os[i];
                else if (os[i] is float) result[i] = (double)(float)os[i];
                else if (os[i] is decimal) result[i] = (double)(decimal)os[i];
                else if (os[i] is long) result[i] = (long)os[i];
                else return null;
            }
            return result;
        }

        private static string FullPath(string path)
        {
            string p = System.Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
            return Path.GetFullPath(p);
        }

        private static void EnsureDirectory(string filePath)
        {
            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
        }

        private static double Round(double v)
        {
            return Math.Round(v, 4, MidpointRounding.AwayFromZero);
        }

        private static void Normalize(ref double x, ref double y, ref double z)
        {
            double len = Math.Sqrt(x * x + y * y + z * z);
            if (len < 1e-14) throw new BridgeException("A direction vector cannot be zero.");
            x /= len; y /= len; z /= len;
        }

        private static object SafeObject(Func<object> f) { try { return f(); } catch (Exception) { return null; } }
        private static string SafeString(Func<string> f) { try { return f(); } catch (Exception) { return ""; } }
        private static int SafeInt(Func<int> f) { try { return f(); } catch (Exception) { return 0; } }
        private static double SafeDouble(Func<double> f, double def) { try { return f(); } catch (Exception) { return def; } }
    }

    internal sealed class UnitContext
    {
        public double Factor;
        private string units;

        public UnitContext(string units)
        {
            this.units = (units ?? "mm").Trim().ToLowerInvariant();
            switch (this.units)
            {
                case "mm": case "millimeter": case "millimeters": Factor = 0.001; break;
                case "cm": case "centimeter": case "centimeters": Factor = 0.01; break;
                case "m": case "meter": case "meters": Factor = 1.0; break;
                case "in": case "inch": case "inches": Factor = 0.0254; break;
                default: throw new BridgeException("Unsupported units '" + units + "'. Use mm, cm, m, or in.");
            }
        }

        public double ToMeters(double value) { return value * Factor; }
    }

    internal static class DatumExtensions
    {
        public static double[] LocalPoint(this Datum d, double u, double v)
        {
            if (d.IsDir)
            {
                return new double[]
                {
                    d.DX + u * d.AX + v * d.BX,
                    d.DY + u * d.AY + v * d.BY,
                    d.DZ + u * d.AZ + v * d.BZ
                };
            }
            return new double[]
            {
                d.X + u * d.AX + v * d.BX,
                d.Y + u * d.AY + v * d.BY,
                d.Z + u * d.AZ + v * d.BZ
            };
        }
    }
}
