using CloudyWing.SchemaExporter.Core;

namespace CloudyWing.SchemaExporter.Infrastructure.Configuration;

/// <summary>
/// 定義應用程式設定的讀取、儲存與驗證作業。
/// </summary>
public interface ISettingsService {
    /// <summary>
    /// 非同步從設定來源載入 Schema 選項。
    /// </summary>
    /// <returns>載入後的 <see cref="SchemaOptions"/> 執行個體。</returns>
    Task<SchemaOptions> LoadAsync();

    /// <summary>
    /// 非同步從設定來源讀取 Schema 選項，但不驗證內容。
    /// </summary>
    /// <returns>讀取後的 <see cref="SchemaOptions"/> 執行個體，內容可能不符合驗證規則。</returns>
    /// <remarks>
    /// 供設定頁載入目前內容後修正錯誤；正式使用設定前仍應呼叫 <see cref="LoadAsync"/>。儲存請用 <see cref="UpdateAsync"/>。
    /// </remarks>
    Task<SchemaOptions> ReadAsync();

    /// <summary>
    /// 非同步以最新的設定內容為基礎更新 Schema 選項並儲存。
    /// </summary>
    /// <param name="update">接收最新讀到的 <see cref="SchemaOptions"/>，回傳要儲存的內容；擲回例外時不寫入。</param>
    /// <returns>實際寫入的 <see cref="SchemaOptions"/>。</returns>
    /// <remarks>
    /// 寫入前設定來源被其他程式改動時，會重新讀取並再次呼叫 <paramref name="update"/>。
    /// <paramref name="update"/> 可能被呼叫多次，且不一定在呼叫端的執行緒上執行，不可有副作用，也不可讀取會隨畫面變動的狀態。
    /// </remarks>
    Task<SchemaOptions> UpdateAsync(Func<SchemaOptions, SchemaOptions> update);

    /// <summary>
    /// 非同步驗證 Schema 選項的內容是否合法。
    /// </summary>
    /// <param name="options">要驗證的 <see cref="SchemaOptions"/> 執行個體。</param>
    /// <returns>驗證通過時回傳 <see langword="true"/>；否則擲回例外。</returns>
    Task<bool> ValidateAsync(SchemaOptions options);
}