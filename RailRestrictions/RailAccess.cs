// Rail Restrictions for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

using Game.Vehicles;

namespace RailRestrictions
{
    /// <summary>Who may use a train track segment.</summary>
    public enum RailAccess : byte
    {
        Both = 0,
        PassengerOnly = 1,
        CargoOnly = 2,
    }

    /// <summary>
    /// The pathfinder refuses an edge when (edge.m_RestrictedVehicles &amp; parameters.m_VehicleTypes) != 0
    /// (PathfindJobs.DisallowConnection). CarTypes uses bits 0x0001-0x0800; trains and track edges leave
    /// the field empty in the base game. Two unused bits mark the train kind:
    /// the edge carries the bit of the kind it refuses, the train's path request carries its own kind.
    /// </summary>
    public static class RailBits
    {
        public const CarTypes PassengerTrain = (CarTypes)0x4000;
        public const CarTypes CargoTrain = (CarTypes)0x8000;
        public const CarTypes All = PassengerTrain | CargoTrain;

        /// <summary>Bits for the track edge: the kinds of train that may NOT drive there.</summary>
        public static CarTypes Refused(RailAccess access)
        {
            switch (access)
            {
                case RailAccess.PassengerOnly: return CargoTrain;
                case RailAccess.CargoOnly: return PassengerTrain;
                default: return CarTypes.None;
            }
        }
    }
}
