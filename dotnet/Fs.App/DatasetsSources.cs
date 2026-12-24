// What the Data sets screen reads besides the scenario: the storage report of data/storage.ts and the planned data of
// scenario/estimate.ts. A shell registers them; without one the screen says so in the TypeScript's words.
namespace Fs.App;

public interface IPhoneStorage
{
    Task<PhoneStorage> Report();
    Task<(double Removed, double Bytes)> ClearCache(string kind);
    Task<bool> DeleteAreaPack(string id);
}

public interface IDataPlan
{
    /// <summary>The planned data of the Setup's choice; null when there is no choice to plan.</summary>
    Task<DatasetRecord[]?> Plan();
}
