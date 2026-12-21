using System;
using System.Collections.Generic;
using System.Linq;
using VillageLooks;

static class CheckLineage
{
    static int checks;
    static void Check(bool success,string name)
    {
        if(!success)throw new InvalidOperationException(name);
        ++checks;
    }

    static void Verify(Features child,Features mother,Features father)
    {
        int n=0;
        for(int i=0;i<(int)Trait.Count;i++)
        {
            bool paternal=(child.FromSecond & (1<<i))!=0;
            Check(child.Value((Trait)i)==(paternal?father:mother).Value((Trait)i),"unexpected feature");
            if(paternal)n++;
        }
        Check(n==5 && child.Blended,"unbalanced contribution");
    }

    public static void Main()
    {
        int calls=0;
        int[] Parents(int id)
        {
            ++calls;
            if(id==63 || id==88)return new[]{-11,-1};
            if(id==211)return new[]{63,49};
            if(id==212)return new[]{211,97};
            if(id==213)return new[]{-11};
            if(id==214)return new[]{-1,-1};
            if(id==215)return new[]{215};
            if(id==216)return new[]{217,218};
            if(id==217)return new[]{216};
            if(id>=1000)return new[]{-11,-1};
            return Array.Empty<int>();
        }
        var normal=new Lineage("惠特利",Parents);
        var bare=new Lineage("惠特利",null);
        var mother=normal.For(-11);var father=normal.For(-1);
        Check(bare.For(-11).Code()==mother.Code() && bare.For(-1).Code()==father.Code(),"founders changed");
        Verify(normal.For(63),mother,father);Verify(normal.For(88),mother,father);
        Verify(normal.For(211),normal.For(63),normal.For(49));
        Verify(normal.For(212),normal.For(211),normal.For(97));
        Verify(normal.For(213),mother,bare.For(213));
        Verify(normal.For(214),father,bare.For(214));
        Check(!normal.For(215).Blended,"self as parent");
        Check(normal.For(216)!=null && normal.For(217)!=null,"cycle recovery");
        var other=new Lineage("other",Parents);
        Check(other.For(-11).Code()!=mother.Code(),"world seed");
        Check(!bare.For(63).Blended,"no false ancestor");
        var again=new Lineage("惠特利",Parents);
        foreach(int i in new[]{212,211,88,63,97,49,-11,-1,214,213})
            Check(again.For(i).Code()==normal.For(i).Code(),"reload/order "+i);
        var old=calls;
        for(int i=0;i<5000;i++)normal.For(63);
        Check(old==calls,"lineage cache misses");
        var distribution=new int[(int)Trait.Count];
        var builds=new int[3];
        var masks=new HashSet<int>();
        for(int i=1000;i<11000;i++)
        {
            var kid=normal.For(i);
            Verify(kid,mother,father);
            masks.Add(kid.FromSecond);
            builds[bare.For(i).Build]++;
            for(int j=0;j<distribution.Length;j++)if((kid.FromSecond&(1<<j))!=0)distribution[j]++;
        }
        Check(masks.Count==252,"not all masks reached");
        Check(distribution.All(x=>x>4650 && x<5350),"feature bias");
        Check(builds.All(x=>x>3000 && x<3700),"build bias");
        Console.WriteLine("Lineage PASS. Checks="+checks+" masks="+masks.Count+" unique founder builds="+String.Join("/",builds));
        Console.WriteLine("Paternal traits / 10000 = "+String.Join(",",distribution));
    }
}
