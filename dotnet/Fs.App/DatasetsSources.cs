// What the Data sets screen reads of the device's storage (data/storage.ts). LocalData.cs does it; without it the screen
// says so in the TypeScript's words. Before a run the planned data comes from ISetupData.Estimate (SetupData.cs).
namespace Fs.App;

public interface IPhoneStorage
{
    Task<PhoneStorage> Report();
    Task<(double Removed, double Bytes)> ClearCache(string kind);
    Task<bool> DeleteAreaPack(string id);
}
