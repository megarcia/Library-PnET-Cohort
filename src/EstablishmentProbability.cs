using System;
using System.Collections.Generic;
using Landis.Core;
using Landis.Library.Parameters;
namespace Landis.Library.PnETCohorts
{
    public class EstablishmentProbability : IEstablishmentProbability
    {
        private LocalOutput establishment_siteoutput;
        private List<ISpeciesPnET> _hasEstablished;
        private Dictionary<ISpeciesPnET, float> _pest;
        private Dictionary<ISpeciesPnET, float> _fwater;
        private Dictionary<ISpeciesPnET, float> _frad;

        public bool HasEstablished(ISpeciesPnET species)
        {
            return _hasEstablished.Contains(species);
        }
       
        public Library.Parameters.Species.AuxParm<float> Probability
        {
            get
            {
                Library.Parameters.Species.AuxParm<float> probability = new Library.Parameters.Species.AuxParm<float>(Globals.ModelCore.Species);
                foreach (ISpecies species in Globals.ModelCore.Species)
                {
                    ISpeciesPnET speciespnet = SpeciesParameters.SpeciesPnET[species];
                    probability[species] = _pest[speciespnet];
                }
                return probability; // 0.0-1.0 index
            }
        }

        public string Header
        {
            get
            {
                return "Year, Species, Pest, FWater_Avg, FRad_Avg, ActiveMonths, Est";
            }
        }
        
        public float Get_FWater(ISpeciesPnET species)
        {
            return _fwater[species];
        }

        public float Get_FRad(ISpeciesPnET species)
        {
            return _frad[species];
        }

        public Dictionary<ISpeciesPnET,float> Calculate_Establishment_Month(IEcoregionPnETVariables pnetvars,
                                                                            IEcoregionPnET ecoregion,
                                                                            float PAR, IHydrology hydrology, 
                                                                            float minHalfSat, float maxHalfSat, 
                                                                            bool invertPest, float propRootAboveFrost)
        {
            Dictionary<ISpeciesPnET, float> estabDict = new Dictionary<ISpeciesPnET, float>();
            float halfSatRange = maxHalfSat - minHalfSat;
            foreach (ISpeciesPnET species in SpeciesParameters.SpeciesPnET.AllSpecies)
            {
                if ((pnetvars.Tmin > species.PsnTMin )
                    && (pnetvars.Tmax < species.PsnTMax) 
                    && (propRootAboveFrost > 0))
                {
                    // Adjust HalfSat for CO2 effect
                    float halfSatIntercept = species.HalfSat - 350 * species.CO2HalfSatEff;
                    float adjHalfSat = species.CO2HalfSatEff * pnetvars.CO2 + halfSatIntercept;
                    float frad = (float)Math.Min(1.0, Math.Pow(Cohort.ComputeFrad(PAR, adjHalfSat), 2) / Math.Pow(species.EstRad, 2));
                    float adjFrad = frad;
                    // Optional adjustment to invert Pest based on relative halfSat
                    if (invertPest && (halfSatRange > 0))
                    {
                        float frad_adj_int = (species.HalfSat - minHalfSat) / halfSatRange;
                        float frad_slope = (frad_adj_int * 2) - 1;
                        adjFrad = 1 - frad_adj_int + frad * frad_slope;
                    }
                    float PressureHead = hydrology.PressureHeadTable.CalculateWaterPressure(hydrology.Water, ecoregion.SoilType);
                    float fwater = (float)Math.Min(1.0, Math.Pow(Cohort.ComputeFWater(species.H1, species.H2, species.H3, species.H4, PressureHead), 2) / Math.Pow(species.EstMoist, 2));
                    float pest = (float) Math.Min(1.0, adjFrad * fwater);
                    estabDict[species] = pest;
                    _fwater[species] = fwater;
                    _frad[species] = adjFrad;
                }
            }
            return estabDict;
        }

        public void ResetPerTimeStep()
        {
            _pest = new Dictionary<ISpeciesPnET, float>();
            _fwater = new Dictionary<ISpeciesPnET, float>();
            _frad = new Dictionary<ISpeciesPnET, float>();
            _hasEstablished = new List<ISpeciesPnET>();
            foreach (ISpeciesPnET species in SpeciesParameters.SpeciesPnET.AllSpecies)
            {
                _pest.Add(species, 0);
                _fwater.Add(species, 0);
                _frad.Add(species, 0);
            }
        }

        public EstablishmentProbability(string SiteOutputName, string FileName)
        {
            ResetPerTimeStep();
            if ((SiteOutputName != null) && (FileName != null))
                establishment_siteoutput = new LocalOutput(SiteOutputName, "Establishment.csv", Header );            
        }

        public void EstablishmentTrue(ISpeciesPnET species)
        {
            _hasEstablished.Add(species);
        }
        
        public void RecordPest(int year, ISpeciesPnET species, float annualPest, float annualfWater, 
                               float annualfRad, bool estab, int monthCount)
        {
            if (estab && !HasEstablished(species))
                _hasEstablished.Add(species);
            if (establishment_siteoutput != null)
            {
                if (monthCount == 0)
                    establishment_siteoutput.Add(year.ToString() + "," + species.Name + "," + annualPest + "," + 0 + "," + 0 + ","+ 0 +"," + HasEstablished(species));
                else
                    establishment_siteoutput.Add(year.ToString() + "," + species.Name + "," + annualPest + "," + annualfWater + "," + annualfRad + "," + monthCount + "," + HasEstablished(species));
                // TODO: win time by reducing calls to write
                establishment_siteoutput.Write();
            }
            // Record annualPest to be accessed as Probability
            _pest[species] = annualPest;
        }
    }
}
