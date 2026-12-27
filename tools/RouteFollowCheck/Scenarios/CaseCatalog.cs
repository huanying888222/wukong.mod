namespace WkAccess.RouteFollowCheck
{
    public static class CaseCatalog
    {
        public static List<CaseDefinition> All()
        {
            var list = new List<CaseDefinition>();
            A_Inputs.Register(list);
            B_Inputs.Register(list);
            C_Inputs.Register(list);
            D_Inputs.Register(list);
            E_Inputs.Register(list);
            StartupRecoveryCases.Register(list);
            E_Inputs.RegisterReview(list);
            CaveCases.Register(list);
            return list;
        }
    }
}
