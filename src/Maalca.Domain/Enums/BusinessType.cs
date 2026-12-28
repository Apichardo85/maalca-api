namespace Maalca.Domain.Enums;

public enum BusinessType
{
    Restaurant   = 0,
    Barber       = 1,
    Service      = 2,
    Retail       = 3,
    Creator      = 4,   // CiriWhispers y similares
    Publisher    = 5,   // Editorial MaalCa
    Professional = 6,   // Dr. Pichardo y similares
    Community    = 7,   // MaalCa Comunidad — comedores, bancos de alimentos, causas
    Dealer       = 8,   // Autoventas / concesionarios — inventario de vehículos (VehicleListing)
    Embarque     = 9    // Compañías de envíos — recogidas, tarifario y rutas (Embarques.cs)
}
