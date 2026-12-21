using System;
using System.Collections.Generic;

namespace VillageLooks
{
    // Proportions and colours are cosmetic. No Unity or game dependencies.
    internal enum Trait { Width, Jaw, Eye, Brow, Nose, Mouth, Iris, Frame, Shoulder, Cheek, Count }

    internal sealed class Features
    {
        private readonly byte[] values;
        internal readonly uint Seed;
        internal readonly int First, Second, FromSecond;
        internal Features(uint seed,byte[] genes,int a=0,int b=0,int mask=0)
        {
            values=genes;Seed=seed;First=a;Second=b;FromSecond=mask;
        }
        internal byte Value(Trait t)=>values[(int)t];
        internal float this[Trait t]=>Value(t)/255f;
        internal string Code()=>BitConverter.ToString(values);
        internal bool Blended=>FromSecond!=0;
        internal int Build=>Math.Min(2,Value(Trait.Frame)*3/256);
    }

    // Only the stable world seed, character ID and parent links participate.
    // Reconstruct ancestors by ID even if they have left the settlement. Never
    // use a live weight, outfit, name, or a changing in-game random generator.
    internal sealed class Lineage
    {
        private readonly Dictionary<int,Features> known=new Dictionary<int,Features>();
        private readonly HashSet<int> path=new HashSet<int>();
        private readonly uint world;
        private readonly Func<int,int[]> parents;
        internal Lineage(string mapSeed,Func<int,int[]> parentLookup)
        {
            uint state=2166136261u;
            foreach(char c in mapSeed??"")state=unchecked((state^c)*16777619u);
            world=Scramble(state);
            parents=parentLookup;
        }

        private static uint Scramble(uint x)
        {
            unchecked {x^=x>>16; x*=0x7feb352du; x^=x>>15; x*=0x846ca68bu;return x^(x>>16);}
        }

        private Features Founder(int id)
        {
            uint seed=Scramble(world ^ unchecked((uint)id));
            var genes=new byte[(int)Trait.Count];
            for(int i=0;i<genes.Length;i++)
                genes[i]=(byte)(Scramble(unchecked(seed+0x9e3779b9u*(uint)(i+1)))>>24);
            return new Features(seed,genes);
        }

        internal Features For(int id)
        {
            if(known.TryGetValue(id,out var result))return result;
            if(path.Count>=32 || !path.Add(id))return Founder(id);
            try
            {
                var ids=parents?.Invoke(id);
                var own=Founder(id);
                if(ids==null || ids.Length==0 || ids[0]==id)return known[id]=own;
                int a=ids[0];
                bool hasB=ids.Length>1 && ids[1]!=id && ids[1]!=a;
                var first=For(a);
                var second=hasB?For(ids[1]):own;
                // Draw five distinct loci from each parent. A balanced draw
                // keeps both parents represented even with a small trait count.
                int mask=0,remaining=(int)Trait.Count/2;
                var genes=new byte[(int)Trait.Count];
                for(int i=0;i<genes.Length;i++)
                {
                    bool fromB=Scramble(unchecked(own.Seed+0x51de11u*(uint)(i+1)))%(uint)(genes.Length-i)<remaining;
                    if(fromB){mask|=1<<i;remaining--;}
                    genes[i]=(fromB?second:first).Value((Trait)i);
                }
                return known[id]=new Features(own.Seed,genes,a,hasB?ids[1]:id,mask);
            }
            finally{path.Remove(id);}
        }
    }
}
