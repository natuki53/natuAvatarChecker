using System.Collections.Generic;
using UnityEditor;
using Control = VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu.Control;
using VRC.SDK3.Avatars.ScriptableObjects;
using static VrcAvatarChecker.CheckerPreferences;

namespace VrcAvatarChecker
{
    /// <summary>Expression Parameters とメニューを確認する（NDMF 適用後のコピーを見る）。</summary>
    public static class ExpressionChecks
    {
        private const string Cat = CheckCategory.Expression;
        private const int MenuControlLimit = 8;

        public static void Run(CheckContext ctx)
        {
            var d = ctx.CopyDescriptor;
            if (!d.customExpressions)
            {
                ctx.Report.Add(CheckSeverity.Info, Cat, Tr("Expressions のカスタマイズがオフです（VRChat 既定のメニューを使用）。", "Custom expressions are off. VRChat will use the default menu."),
                    Tr("独自のメニューやパラメーターを使う場合は Descriptor の Expressions > Customize を有効にしてください。", "Enable Expressions > Customize to use custom menus or parameters."), "");
                return;
            }
            CheckParameters(ctx, d.expressionParameters);
            CheckMenus(ctx, d.expressionsMenu);
        }

        private static void CheckParameters(CheckContext ctx, VRCExpressionParameters parameters)
        {
            if (parameters == null)
            {
                ctx.Report.Add(CheckSeverity.Warn, Cat, Tr("Expression Parameters が未設定です。", "Expression Parameters are missing."),
                    Tr("Descriptor の Expressions > Parameters にパラメーターのアセットを指定してください。", "Assign an asset to Expressions > Parameters."), "");
                return;
            }

            var seen = new HashSet<string>();
            int count = 0;
            if (parameters.parameters != null)
            {
                foreach (var p in parameters.parameters)
                {
                    count++;
                    if (string.IsNullOrEmpty(p.name))
                    {
                        ctx.AddAsset(CheckSeverity.Error, Cat, Tr("名前が空のパラメーターがあります。", "A parameter name is empty."),
                            Tr("Expression Parameters から空の行を削除してください。", "Remove blank rows from Expression Parameters."), OriginalAsset(ctx, parameters));
                    }
                    else if (!seen.Add(p.name))
                    {
                        ctx.AddAsset(CheckSeverity.Error, Cat, Tr($"パラメーター名が重複しています: {p.name}", $"Duplicate parameter name {p.name}."),
                            Tr("同じ名前の行を 1 つにまとめてください。", "Keep one entry per name."), OriginalAsset(ctx, parameters));
                    }
                }
            }

            // 同期パラメーターの使用量は SDK 側の計算結果と上限値を使う
            int cost = parameters.CalcTotalCost();
            int limit = VRCExpressionParameters.MAX_PARAMETER_COST;
            ctx.Report.AddMetric(Tr("Expression パラメーター数", "Expression parameter count"), count.ToString());
            ctx.Report.AddMetric(Tr("同期パラメーター使用量", "Synced parameter usage"), $"{cost} / {limit} bit");
            if (cost > limit)
            {
                ctx.AddAsset(CheckSeverity.Error, Cat, Tr($"同期パラメーターが上限を超えています（{cost} / {limit} bit）。", $"Synced parameters exceed the limit ({cost} / {limit} bits)."),
                    Tr("使っていないパラメーターを消すか、Synced のチェックを外してください。Modular Avatar の追加分も含めた値です。", "Remove unused parameters or turn off Synced. The total includes Modular Avatar."),
                    OriginalAsset(ctx, parameters));
            }
            else if (cost > limit * 0.9f)
            {
                ctx.AddAsset(CheckSeverity.Info, Cat, Tr($"同期パラメーターの使用量が上限の 90% を超えています（{cost} / {limit} bit）。", $"Synced parameter usage exceeds 90% ({cost} / {limit} bits)."),
                    Tr("これ以上ギミックを追加すると上限を超える可能性があります。", "Adding features could exceed the limit."), OriginalAsset(ctx, parameters));
            }
        }

        private static void CheckMenus(CheckContext ctx, VRCExpressionsMenu menu)
        {
            if (menu == null)
            {
                ctx.Report.Add(CheckSeverity.Info, Cat, Tr("Expressions Menu が未設定です。", "Expressions Menu is missing."),
                    Tr("メニューを使う場合は Descriptor の Expressions > Menu にアセットを指定してください。", "Assign a menu asset under Expressions > Menu if needed."), "");
                return;
            }

            // A shared submenu can have many parents. Visit it once, tracking the current
            // branch separately to distinguish a loop from a shared reference.
            var visited = new HashSet<VRCExpressionsMenu>();
            var branch = new HashSet<VRCExpressionsMenu>();
            var pending = new Stack<(VRCExpressionsMenu menu, string path, bool exit)>();
            pending.Push((menu, menu.name, false));
            while (pending.Count > 0)
            {
                var (page, path, exit) = pending.Pop();
                if (exit) { branch.Remove(page); continue; }
                if (!visited.Add(page)) continue;
                branch.Add(page);
                pending.Push((page, path, true));
                if (page.controls == null) continue;
                var asset = ctx.Workspace.NdmfApplied || !AssetDatabase.Contains(page)
                    ? ctx.OriginalDescriptor.expressionsMenu : page;
                if (page.controls.Count > MenuControlLimit)
                    ctx.AddAsset(CheckSeverity.Error, Cat,
                        Tr($"「{path}」には {page.controls.Count} 項目あります（上限 {MenuControlLimit}）。", $"{path} has {page.controls.Count} controls (limit {MenuControlLimit})."),
                        Tr("サブメニューに分けてください。", "Split the controls into submenus."), asset);

                foreach (var c in page.controls)
                {
                    if (c == null) continue;
                    var label = path + " / " + c.name;
                    CheckReference(ctx, asset, label, c.parameter?.name, ParameterUse.Main);
                    int axes = c.type == Control.ControlType.RadialPuppet ? 1 :
                        c.type == Control.ControlType.TwoAxisPuppet ? 2 : c.type == Control.ControlType.FourAxisPuppet ? 4 : 0;
                    // The SDK checks every serialized name, but only active axes reject Bool.
                    if (c.subParameters != null)
                        for (int i = 0; i < c.subParameters.Length; i++)
                            CheckReference(ctx, asset, label + $" [{i + 1}]", c.subParameters[i]?.name,
                                i < axes ? ParameterUse.Axis : ParameterUse.Hidden);
                    if (c.type != Control.ControlType.SubMenu) continue;
                    if (!c.subMenu)
                        ctx.AddAsset(CheckSeverity.Warn, Cat, Tr($"サブメニューが未設定です: {label}", $"Missing submenu for {label}."),
                            Tr("サブメニューを指定するか、項目を削除してください。", "Assign or remove the submenu."), asset);
                    else if (branch.Contains(c.subMenu))
                        ctx.AddAsset(CheckSeverity.Error, Cat, Tr($"メニューが循環参照しています: {label}", $"Menu loop at {label}."),
                            Tr("親メニューへのリンクを確認してください。", "Check links back to parent menus."), asset);
                    else if (!visited.Contains(c.subMenu)) pending.Push((c.subMenu, label, false));
                }
            }
            ctx.Report.AddMetric(Tr("メニュー数", "Menu count"), visited.Count.ToString());
        }

        private enum ParameterUse { Main, Axis, Hidden }

        private static void CheckReference(CheckContext ctx, VRCExpressionsMenu asset, string label, string name, ParameterUse use)
        {
            var parameters = ctx.CopyDescriptor.expressionParameters;
            if (!parameters || string.IsNullOrEmpty(name)) return;
            var p = parameters.FindParameter(name);
            if (p == null)
                ctx.AddAsset(CheckSeverity.Error, Cat,
                    Tr($"「{label}」の「{name}」が Expression Parameters にありません。", $"{label} references undefined parameter {name}."),
                    use == ParameterUse.Hidden
                        ? Tr("種類の変更前に使っていた軸の参照が残っています。SDK は非表示の軸も検査します。元の種類に戻して不要な参照を消し、再度種類を変更してください。",
                            "The SDK also checks hidden axes. Switch back to the previous control type, clear the stale reference, then switch again.")
                        : Tr("メニューに旧名が残っていないか、MA Parameters のリネームも含めて確認してください。", "Check the control and MA parameter remapping for stale names."), asset);
            else if (use != ParameterUse.Hidden)
            {
                if (use == ParameterUse.Axis && p.valueType == VRCExpressionParameters.ValueType.Bool)
                    ctx.AddAsset(CheckSeverity.Error, Cat,
                        Tr($"「{label}」の軸「{name}」に Bool は使えません。", $"{label} uses Bool for puppet axis {name}."),
                        Tr("軸には連続値を扱う Float を指定してください。", "Use a Float for continuous input."), asset);
                ctx.Report.AddMetric(label + " / " + name, $"{p.valueType}   Synced {(p.networkSynced ? "ON" : "OFF")}   Saved {(p.saved ? "ON" : "OFF")}");
            }
        }

        /// <summary>NDMF が作ったコピーのアセットではなく、元のアバターが指すアセットを返す。</summary>
        private static UnityEngine.Object OriginalAsset(CheckContext ctx, VRCExpressionParameters fromCopy)
        {
            var original = ctx.OriginalDescriptor.expressionParameters;
            return original != null ? original : fromCopy;
        }
    }
}
