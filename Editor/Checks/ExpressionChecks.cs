using System.Collections.Generic;
using VRC.SDK3.Avatars.ScriptableObjects;
using static VrcAvatarChecker.CheckerPreferences;

namespace VrcAvatarChecker
{
    /// <summary>Expression Parameters とメニューを確認する（NDMF 適用後のコピーを見る）。</summary>
    public static class ExpressionChecks
    {
        private const string Cat = CheckCategory.Expression;
        // VRChat の仕様値（メニューのコントロール数・階層の上限）
        private const int MenuControlLimit = 8;
        private const int MenuDepthLimit = 8;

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

            int menuCount = 0;
            CheckMenuRecursive(ctx, menu, 1, new HashSet<VRCExpressionsMenu>(), ref menuCount);
            ctx.Report.AddMetric(Tr("メニュー数", "Menu count"), menuCount.ToString());
        }

        private static void CheckMenuRecursive(CheckContext ctx, VRCExpressionsMenu menu, int depth,
            HashSet<VRCExpressionsMenu> path, ref int menuCount)
        {
            menuCount++;
            path.Add(menu);

            if (depth > MenuDepthLimit)
            {
                ctx.AddAsset(CheckSeverity.Error, Cat, Tr($"メニューの階層が上限 {MenuDepthLimit} を超えています（{menu.name}）。", $"Menu depth exceeds {MenuDepthLimit} at {menu.name}."),
                    Tr("サブメニューの入れ子を浅くしてください。", "Use fewer nested submenus."), menu);
            }

            var controls = menu.controls;
            if (controls == null)
            {
                path.Remove(menu);
                return;
            }

            if (controls.Count > MenuControlLimit)
            {
                ctx.AddAsset(CheckSeverity.Error, Cat, Tr($"メニュー「{menu.name}」のコントロールが {controls.Count} 個あります（上限 {MenuControlLimit}）。", $"Menu {menu.name} has {controls.Count} controls (limit {MenuControlLimit})."),
                    Tr("サブメニューに分けて 8 個以内にしてください。", "Group controls into submenus with up to 8 controls each."), menu);
            }

            foreach (var control in controls)
            {
                if (control.type != VRCExpressionsMenu.Control.ControlType.SubMenu)
                {
                    continue;
                }
                if (control.subMenu == null)
                {
                    ctx.AddAsset(CheckSeverity.Warn, Cat, Tr($"サブメニューが未設定です: {control.name}", $"Missing submenu for {control.name}."),
                        Tr("開いても何も表示されません。サブメニューのアセットを指定するか、項目を削除してください。", "Assign a submenu or remove the unused control."), menu);
                    continue;
                }
                if (path.Contains(control.subMenu))
                {
                    ctx.AddAsset(CheckSeverity.Error, Cat, Tr($"メニューが循環参照しています: {control.name}", $"Menu loop detected at {control.name}."),
                        Tr("サブメニューが親メニューを指していないか確認してください。", "Check whether a submenu links back to a parent."), menu);
                    continue;
                }
                CheckMenuRecursive(ctx, control.subMenu, depth + 1, path, ref menuCount);
            }

            path.Remove(menu);
        }

        /// <summary>NDMF が作ったコピーのアセットではなく、元のアバターが指すアセットを返す。</summary>
        private static UnityEngine.Object OriginalAsset(CheckContext ctx, VRCExpressionParameters fromCopy)
        {
            var original = ctx.OriginalDescriptor.expressionParameters;
            return original != null ? original : fromCopy;
        }
    }
}
