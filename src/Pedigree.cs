using System;
using System.Collections.Generic;

namespace VillageGenerations
{
    public sealed partial class Plugin
    {
        private string marriageBlock;
        private static bool InParentAgeRange(int age, int min, int max) => age >= Math.Max(14, min) && age <= max;
        private static bool CanStartPregnancy(bool pregnant, bool nursing, bool pause) => !pregnant && !(nursing && pause);
        private static bool MeetsAffection(float a, float b, float min) => a >= min && b >= min;

        private void SelectPartner(bool first, string id)
        {
            if (first) selectedPartnerA = id;
            else selectedPartnerB = id;
            RefreshMarriageBlock();
        }

        private void RefreshMarriageBlock()
        {
            marriageBlock = runtimeState == null ? null :
                new Pedigree(runtimeState, filterCloseKin.Value).Block(selectedPartnerA, selectedPartnerB);
        }

        // Built on selection or a daily roll, never on a UI repaint. IDs survive death and travel.
        private sealed class Pedigree
        {
            private readonly Dictionary<string, HashSet<string>> parents = new Dictionary<string, HashSet<string>>();
            private readonly Dictionary<string, HashSet<string>> ancestors = new Dictionary<string, HashSet<string>>();

            public Pedigree(SaveState state, bool filter)
            {
                if (!filter) return;
                foreach (var link in state.FamilyLinks)
                {
                    if (link == null || String.IsNullOrEmpty(link.ChildId)) continue;
                    if (!parents.TryGetValue(link.ChildId, out var ids))
                        parents.Add(link.ChildId, ids = new HashSet<string>());
                    if (link.ParentIds != null)
                        foreach (var id in link.ParentIds)
                            if (!String.IsNullOrEmpty(id)) ids.Add(id);
                    if (!String.IsNullOrEmpty(link.MotherId)) ids.Add(link.MotherId);
                    ids.Remove(link.ChildId);
                }
            }

            private HashSet<string> Ancestors(string person)
            {
                if (ancestors.TryGetValue(person, out var seen)) return seen;
                seen = new HashSet<string>();
                var pending = new Stack<string>();
                pending.Push(person);
                while (pending.Count != 0)
                    if (parents.TryGetValue(pending.Pop(), out var ids))
                        foreach (string id in ids)
                            if (seen.Add(id)) pending.Push(id);
                ancestors.Add(person, seen);
                return seen;
            }

            private bool Siblings(string a, string b) =>
                parents.TryGetValue(a, out var left) && parents.TryGetValue(b, out var right) && left.Overlaps(right);

            private bool IsParentsSibling(string adult, string child)
            {
                if (parents.TryGetValue(child, out var ids))
                    foreach (string id in ids)
                        if (Siblings(adult, id)) return true;
                return false;
            }

            public string Block(string a, string b)
            {
                if (String.IsNullOrEmpty(a) || String.IsNullOrEmpty(b)) return null;
                if (a == b) return "请选择两位不同的村民";
                if (parents.Count == 0) return null;
                if (Ancestors(a).Contains(b) || Ancestors(b).Contains(a)) return "直系血亲不能婚配";
                if (Siblings(a,b)) return "兄弟姐妹不能婚配（含同父或同母）";
                if (IsParentsSibling(a,b) || IsParentsSibling(b,a)) return "叔伯姑舅姨与侄甥不能婚配";
                return null;
            }
        }

        private static IEnumerable<ParentPair> DailyPairs(SaveState state, List<ParentCandidate> women,
            List<ParentCandidate> men, Func<string,string,bool> mutual, int slots, float marriedChance,
            float unpairedChance, System.Random rng, bool filter)
        {
            if (slots <= 0 || women.Count == 0 || men.Count == 0) yield break;
            var pedigree = new Pedigree(state, filter);
            bool married = state.Relationships.Exists(r => !r.Ended);
            var pairs = new List<ParentPair>();
            foreach (var mother in women)
            {
                string spouse = married ? GetActiveSpouseId(state, mother.Id) : null;
                foreach (var father in men)
                {
                    if (married && spouse != father.Id) continue;
                    if (pedigree.Block(mother.Id, father.Id) != null || !mutual(mother.Id, father.Id)) continue;
                    pairs.Add(new ParentPair { Mother = mother, Father = father });
                }
            }
            float chance = ClampChance(married ? marriedChance : unpairedChance);
            var drawn = new HashSet<string>();
            for (int i = 0; i < pairs.Count && slots > 0; ++i)
            {
                int index = rng.Next(i, pairs.Count);
                var pair = pairs[index];
                pairs[index] = pairs[i];
                if (drawn.Contains(pair.Mother.Id) || drawn.Contains(pair.Father.Id)) continue;
                drawn.Add(pair.Mother.Id);
                drawn.Add(pair.Father.Id);
                if (rng.NextDouble() >= chance) continue;
                slots--;
                yield return pair;
            }
        }
    }
}
