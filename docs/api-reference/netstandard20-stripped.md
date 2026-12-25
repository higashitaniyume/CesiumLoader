# `.NET Standard 2.0` 不可用（被裁剪）成员全量清单

> 基线：Astral Party 国服 3.3.0 / Unity 2022.3.62f3（IL2CPP v31 + HybridCLR）。本清单列出 `netstandard 2.0` 全部公开类型与公开/受保护成员中被游戏 AOT 裁剪的条目，调用以下任意类型或成员重载在热更侧 JIT 时均会抛出 `TypeLoadException` 或 `MissingMethodException: MethodNotFind`（且同方法内 `try/catch` 无法捕获）。

- **整类被裁剪**：`996` 个公开类型
- **部分成员被裁剪**：`699` 个存活类型上的 `5,339` 个成员/重载
- **不可用成员合计**：`13,930` / `26,823`（`51.93%`）
- 相关文档：[可用成员全量清单](netstandard20-usable.md) · [兼容性总览](../API-Compatibility-Overview.md) · [静态分析器](../SDK-TestingAndAnalyzers.md)

---

## 一、整类被裁剪的类型（996 个）

### `Microsoft.Win32.SafeHandles`（6 个类型）

```text
class Microsoft.Win32.SafeHandles.CriticalHandleMinusOneIsInvalid  // 2 members stripped
class Microsoft.Win32.SafeHandles.CriticalHandleZeroOrMinusOneIsInvalid  // 2 members stripped
class Microsoft.Win32.SafeHandles.SafeMemoryMappedFileHandle  // 1 members stripped
class Microsoft.Win32.SafeHandles.SafeMemoryMappedViewHandle  // 1 members stripped
class Microsoft.Win32.SafeHandles.SafePipeHandle  // 2 members stripped
class Microsoft.Win32.SafeHandles.SafeX509ChainHandle  // 1 members stripped
```

### `System`（27 个类型）

```text
class System.ApplicationId  // 10 members stripped
class System.DataMisalignedException  // 3 members stripped
class System.FileStyleUriParser  // 1 members stripped
class System.FtpStyleUriParser  // 1 members stripped
class System.GenericUriParser  // 1 members stripped
enum System.GenericUriParserOptions  // 12 members stripped
class System.GopherStyleUriParser  // 1 members stripped
class System.HttpStyleUriParser  // 1 members stripped
interface System.IObservable`1  // 1 members stripped
interface System.IObserver`1  // 3 members stripped
class System.InsufficientMemoryException  // 3 members stripped
class System.Lazy`2  // 7 members stripped
class System.LdapStyleUriParser  // 1 members stripped
enum System.LoaderOptimization  // 6 members stripped
class System.LoaderOptimizationAttribute  // 3 members stripped
class System.MTAThreadAttribute  // 1 members stripped
class System.NetPipeStyleUriParser  // 1 members stripped
class System.NetTcpStyleUriParser  // 1 members stripped
class System.NewsStyleUriParser  // 1 members stripped
class System.Progress`1  // 5 members stripped
class System.StringNormalizationExtensions  // 4 members stripped
class System.Tuple`1  // 5 members stripped
class System.Tuple`5  // 9 members stripped
class System.Tuple`6  // 10 members stripped
class System.Tuple`7  // 11 members stripped
class System.Tuple`8  // 12 members stripped
class System.TypeUnloadedException  // 4 members stripped
```

### `System.CodeDom.Compiler`（1 个类型）

```text
class System.CodeDom.Compiler.IndentedTextWriter  // 41 members stripped
```

### `System.Collections`（2 个类型）

```text
class System.Collections.DictionaryBase  // 17 members stripped
class System.Collections.StructuralComparisons  // 2 members stripped
```

### `System.Collections.Concurrent`（8 个类型）

```text
class System.Collections.Concurrent.BlockingCollection`1  // 39 members stripped
class System.Collections.Concurrent.ConcurrentBag`1  // 10 members stripped
class System.Collections.Concurrent.ConcurrentStack`1  // 15 members stripped
enum System.Collections.Concurrent.EnumerablePartitionerOptions  // 2 members stripped
interface System.Collections.Concurrent.IProducerConsumerCollection`1  // 4 members stripped
class System.Collections.Concurrent.OrderablePartitioner`1  // 8 members stripped
class System.Collections.Concurrent.Partitioner  // 8 members stripped
class System.Collections.Concurrent.Partitioner`1  // 4 members stripped
```

### `System.Collections.Generic`（8 个类型）

```text
class System.Collections.Generic.SortedDictionary`2  // 18 members stripped
struct System.Collections.Generic.SortedDictionary`2+Enumerator  // 3 members stripped
class System.Collections.Generic.SortedDictionary`2+KeyCollection  // 4 members stripped
struct System.Collections.Generic.SortedDictionary`2+KeyCollection+Enumerator  // 3 members stripped
class System.Collections.Generic.SortedDictionary`2+ValueCollection  // 4 members stripped
struct System.Collections.Generic.SortedDictionary`2+ValueCollection+Enumerator  // 3 members stripped
class System.Collections.Generic.SortedSet`1  // 34 members stripped
struct System.Collections.Generic.SortedSet`1+Enumerator  // 3 members stripped
```

### `System.Collections.ObjectModel`（2 个类型）

```text
class System.Collections.ObjectModel.ObservableCollection`1  // 17 members stripped
class System.Collections.ObjectModel.ReadOnlyObservableCollection`1  // 7 members stripped
```

### `System.Collections.Specialized`（7 个类型）

```text
struct System.Collections.Specialized.BitVector32+Section  // 9 members stripped
class System.Collections.Specialized.CollectionsUtil  // 5 members stripped
class System.Collections.Specialized.HybridDictionary  // 19 members stripped
interface System.Collections.Specialized.INotifyCollectionChanged  // 2 members stripped
interface System.Collections.Specialized.IOrderedDictionary  // 5 members stripped
class System.Collections.Specialized.NameObjectCollectionBase+KeysCollection  // 4 members stripped
class System.Collections.Specialized.StringEnumerator  // 3 members stripped
```

### `System.ComponentModel`（86 个类型）

```text
class System.ComponentModel.AddingNewEventArgs  // 4 members stripped
delegate System.ComponentModel.AddingNewEventHandler  // 4 members stripped
class System.ComponentModel.AmbientValueAttribute  // 14 members stripped
class System.ComponentModel.AsyncCompletedEventArgs  // 5 members stripped
delegate System.ComponentModel.AsyncCompletedEventHandler  // 4 members stripped
class System.ComponentModel.AsyncOperation  // 5 members stripped
class System.ComponentModel.AsyncOperationManager  // 3 members stripped
class System.ComponentModel.BackgroundWorker  // 21 members stripped
class System.ComponentModel.BindableAttribute  // 12 members stripped
enum System.ComponentModel.BindableSupport  // 3 members stripped
enum System.ComponentModel.BindingDirection  // 2 members stripped
class System.ComponentModel.BindingList`1  // 35 members stripped
class System.ComponentModel.CancelEventArgs  // 4 members stripped
delegate System.ComponentModel.CancelEventHandler  // 4 members stripped
class System.ComponentModel.CategoryAttribute  // 21 members stripped
class System.ComponentModel.ComplexBindingPropertiesAttribute  // 8 members stripped
class System.ComponentModel.ComponentEditor  // 3 members stripped
class System.ComponentModel.ComponentResourceManager  // 4 members stripped
class System.ComponentModel.Container  // 12 members stripped
class System.ComponentModel.ContainerFilterService  // 2 members stripped
class System.ComponentModel.DataErrorsChangedEventArgs  // 2 members stripped
class System.ComponentModel.DataObjectAttribute  // 9 members stripped
class System.ComponentModel.DataObjectFieldAttribute  // 10 members stripped
class System.ComponentModel.DataObjectMethodAttribute  // 7 members stripped
enum System.ComponentModel.DataObjectMethodType  // 5 members stripped
class System.ComponentModel.DefaultBindingPropertyAttribute  // 6 members stripped
class System.ComponentModel.DesignerAttribute  // 10 members stripped
class System.ComponentModel.DoWorkEventArgs  // 4 members stripped
delegate System.ComponentModel.DoWorkEventHandler  // 4 members stripped
class System.ComponentModel.HandledEventArgs  // 4 members stripped
delegate System.ComponentModel.HandledEventHandler  // 4 members stripped
interface System.ComponentModel.IBindingListView  // 7 members stripped
interface System.ComponentModel.ICancelAddNew  // 2 members stripped
interface System.ComponentModel.IComNativeDescriptorHandler  // 12 members stripped
interface System.ComponentModel.IDataErrorInfo  // 2 members stripped
interface System.ComponentModel.IEditableObject  // 3 members stripped
interface System.ComponentModel.IIntellisenseBuilder  // 2 members stripped
interface System.ComponentModel.IListSource  // 2 members stripped
interface System.ComponentModel.INestedContainer  // 1 members stripped
interface System.ComponentModel.INestedSite  // 1 members stripped
interface System.ComponentModel.INotifyDataErrorInfo  // 4 members stripped
interface System.ComponentModel.INotifyPropertyChanging  // 2 members stripped
interface System.ComponentModel.IRaiseItemChangedEvents  // 1 members stripped
interface System.ComponentModel.ISupportInitialize  // 2 members stripped
interface System.ComponentModel.ISupportInitializeNotification  // 3 members stripped
interface System.ComponentModel.ITypedList  // 2 members stripped
class System.ComponentModel.ImmutableObjectAttribute  // 8 members stripped
class System.ComponentModel.InheritanceAttribute  // 11 members stripped
enum System.ComponentModel.InheritanceLevel  // 3 members stripped
class System.ComponentModel.InitializationEventAttribute  // 2 members stripped
class System.ComponentModel.InstallerTypeAttribute  // 5 members stripped
class System.ComponentModel.InstanceCreationEditor  // 3 members stripped
class System.ComponentModel.InvalidAsynchronousStateException  // 4 members stripped
class System.ComponentModel.LicFileLicenseProvider  // 4 members stripped
class System.ComponentModel.License  // 3 members stripped
class System.ComponentModel.LicenseContext  // 5 members stripped
class System.ComponentModel.LicenseException  // 7 members stripped
class System.ComponentModel.LicenseManager  // 12 members stripped
class System.ComponentModel.LicenseProvider  // 2 members stripped
class System.ComponentModel.LicenseProviderAttribute  // 8 members stripped
enum System.ComponentModel.LicenseUsageMode  // 2 members stripped
class System.ComponentModel.ListSortDescription  // 5 members stripped
class System.ComponentModel.ListSortDescriptionCollection  // 8 members stripped
enum System.ComponentModel.ListSortDirection  // 2 members stripped
class System.ComponentModel.LocalizableAttribute  // 8 members stripped
class System.ComponentModel.LookupBindingPropertiesAttribute  // 9 members stripped
class System.ComponentModel.MaskedTextProvider  // 88 members stripped
enum System.ComponentModel.MaskedTextResultHint  // 15 members stripped
class System.ComponentModel.MergablePropertyAttribute  // 8 members stripped
class System.ComponentModel.MultilineStringConverter  // 4 members stripped
class System.ComponentModel.NestedContainer  // 6 members stripped
class System.ComponentModel.ParenthesizePropertyNameAttribute  // 7 members stripped
class System.ComponentModel.PasswordPropertyTextAttribute  // 9 members stripped
class System.ComponentModel.ProgressChangedEventArgs  // 3 members stripped
delegate System.ComponentModel.ProgressChangedEventHandler  // 4 members stripped
class System.ComponentModel.PropertyTabAttribute  // 13 members stripped
enum System.ComponentModel.PropertyTabScope  // 4 members stripped
class System.ComponentModel.RecommendedAsConfigurableAttribute  // 8 members stripped
class System.ComponentModel.RunInstallerAttribute  // 8 members stripped
class System.ComponentModel.RunWorkerCompletedEventArgs  // 3 members stripped
delegate System.ComponentModel.RunWorkerCompletedEventHandler  // 4 members stripped
class System.ComponentModel.SyntaxCheck  // 3 members stripped
class System.ComponentModel.ToolboxItemFilterAttribute  // 9 members stripped
enum System.ComponentModel.ToolboxItemFilterType  // 4 members stripped
class System.ComponentModel.TypeListConverter  // 8 members stripped
class System.ComponentModel.WarningException  // 9 members stripped
```

### `System.ComponentModel.Design`（52 个类型）

```text
class System.ComponentModel.Design.ActiveDesignerEventArgs  // 3 members stripped
delegate System.ComponentModel.Design.ActiveDesignerEventHandler  // 4 members stripped
class System.ComponentModel.Design.CommandID  // 6 members stripped
class System.ComponentModel.Design.ComponentChangedEventArgs  // 5 members stripped
delegate System.ComponentModel.Design.ComponentChangedEventHandler  // 4 members stripped
class System.ComponentModel.Design.ComponentChangingEventArgs  // 3 members stripped
delegate System.ComponentModel.Design.ComponentChangingEventHandler  // 4 members stripped
class System.ComponentModel.Design.ComponentEventArgs  // 2 members stripped
delegate System.ComponentModel.Design.ComponentEventHandler  // 4 members stripped
class System.ComponentModel.Design.ComponentRenameEventArgs  // 4 members stripped
delegate System.ComponentModel.Design.ComponentRenameEventHandler  // 4 members stripped
class System.ComponentModel.Design.DesignerCollection  // 5 members stripped
class System.ComponentModel.Design.DesignerEventArgs  // 2 members stripped
delegate System.ComponentModel.Design.DesignerEventHandler  // 4 members stripped
class System.ComponentModel.Design.DesignerOptionService  // 5 members stripped
class System.ComponentModel.Design.DesignerOptionService+DesignerOptionCollection  // 10 members stripped
class System.ComponentModel.Design.DesignerTransaction  // 11 members stripped
class System.ComponentModel.Design.DesignerTransactionCloseEventArgs  // 4 members stripped
delegate System.ComponentModel.Design.DesignerTransactionCloseEventHandler  // 4 members stripped
class System.ComponentModel.Design.DesignerVerb  // 6 members stripped
class System.ComponentModel.Design.DesignerVerbCollection  // 17 members stripped
class System.ComponentModel.Design.DesigntimeLicenseContext  // 4 members stripped
class System.ComponentModel.Design.DesigntimeLicenseContextSerializer  // 1 members stripped
enum System.ComponentModel.Design.HelpContextType  // 4 members stripped
class System.ComponentModel.Design.HelpKeywordAttribute  // 8 members stripped
enum System.ComponentModel.Design.HelpKeywordType  // 3 members stripped
interface System.ComponentModel.Design.IComponentDiscoveryService  // 1 members stripped
interface System.ComponentModel.Design.IComponentInitializer  // 2 members stripped
interface System.ComponentModel.Design.IDesignerEventService  // 10 members stripped
interface System.ComponentModel.Design.IDesignerFilter  // 6 members stripped
interface System.ComponentModel.Design.IDesignerHostTransactionState  // 1 members stripped
interface System.ComponentModel.Design.IDesignerOptionService  // 2 members stripped
interface System.ComponentModel.Design.IEventBindingService  // 8 members stripped
interface System.ComponentModel.Design.IExtenderProviderService  // 2 members stripped
interface System.ComponentModel.Design.IHelpService  // 7 members stripped
interface System.ComponentModel.Design.IInheritanceService  // 2 members stripped
interface System.ComponentModel.Design.IMenuCommandService  // 8 members stripped
interface System.ComponentModel.Design.IResourceService  // 2 members stripped
interface System.ComponentModel.Design.IRootDesigner  // 2 members stripped
interface System.ComponentModel.Design.ISelectionService  // 10 members stripped
interface System.ComponentModel.Design.IServiceContainer  // 6 members stripped
interface System.ComponentModel.Design.ITreeDesigner  // 2 members stripped
interface System.ComponentModel.Design.ITypeDiscoveryService  // 1 members stripped
interface System.ComponentModel.Design.ITypeResolutionService  // 7 members stripped
class System.ComponentModel.Design.MenuCommand  // 18 members stripped
enum System.ComponentModel.Design.SelectionTypes  // 11 members stripped
class System.ComponentModel.Design.ServiceContainer  // 12 members stripped
delegate System.ComponentModel.Design.ServiceCreatorCallback  // 4 members stripped
class System.ComponentModel.Design.StandardCommands  // 56 members stripped
class System.ComponentModel.Design.StandardToolWindows  // 9 members stripped
class System.ComponentModel.Design.TypeDescriptionProviderService  // 3 members stripped
enum System.ComponentModel.Design.ViewTechnology  // 3 members stripped
```

### `System.ComponentModel.Design.Serialization`（17 个类型）

```text
class System.ComponentModel.Design.Serialization.ComponentSerializationService  // 12 members stripped
class System.ComponentModel.Design.Serialization.ContextStack  // 7 members stripped
class System.ComponentModel.Design.Serialization.DefaultSerializationProviderAttribute  // 3 members stripped
class System.ComponentModel.Design.Serialization.DesignerLoader  // 5 members stripped
class System.ComponentModel.Design.Serialization.DesignerSerializerAttribute  // 6 members stripped
interface System.ComponentModel.Design.Serialization.IDesignerLoaderHost  // 2 members stripped
interface System.ComponentModel.Design.Serialization.IDesignerLoaderHost2  // 4 members stripped
interface System.ComponentModel.Design.Serialization.IDesignerLoaderService  // 3 members stripped
interface System.ComponentModel.Design.Serialization.IDesignerSerializationManager  // 15 members stripped
interface System.ComponentModel.Design.Serialization.IDesignerSerializationProvider  // 1 members stripped
interface System.ComponentModel.Design.Serialization.IDesignerSerializationService  // 2 members stripped
interface System.ComponentModel.Design.Serialization.INameCreationService  // 3 members stripped
struct System.ComponentModel.Design.Serialization.MemberRelationship  // 9 members stripped
class System.ComponentModel.Design.Serialization.MemberRelationshipService  // 8 members stripped
class System.ComponentModel.Design.Serialization.ResolveNameEventArgs  // 4 members stripped
delegate System.ComponentModel.Design.Serialization.ResolveNameEventHandler  // 4 members stripped
class System.ComponentModel.Design.Serialization.SerializationStore  // 5 members stripped
```

### `System.Data`（40 个类型）

```text
enum System.Data.CommandBehavior  // 7 members stripped
enum System.Data.CommandType  // 3 members stripped
enum System.Data.ConflictOption  // 3 members stripped
enum System.Data.ConnectionState  // 6 members stripped
class System.Data.DBConcurrencyException  // 10 members stripped
class System.Data.DataSysDescriptionAttribute  // 2 members stripped
class System.Data.DataTableReader  // 38 members stripped
enum System.Data.DbType  // 27 members stripped
class System.Data.FillErrorEventArgs  // 7 members stripped
delegate System.Data.FillErrorEventHandler  // 4 members stripped
interface System.Data.IColumnMapping  // 4 members stripped
interface System.Data.IColumnMappingCollection  // 7 members stripped
interface System.Data.IDataAdapter  // 9 members stripped
interface System.Data.IDataParameter  // 13 members stripped
interface System.Data.IDataParameterCollection  // 5 members stripped
interface System.Data.IDataReader  // 7 members stripped
interface System.Data.IDataRecord  // 25 members stripped
interface System.Data.IDbCommand  // 20 members stripped
interface System.Data.IDbConnection  // 11 members stripped
interface System.Data.IDbDataAdapter  // 8 members stripped
interface System.Data.IDbDataParameter  // 6 members stripped
interface System.Data.IDbTransaction  // 4 members stripped
interface System.Data.ITableMapping  // 5 members stripped
interface System.Data.ITableMappingCollection  // 7 members stripped
enum System.Data.IsolationLevel  // 7 members stripped
enum System.Data.KeyRestrictionBehavior  // 2 members stripped
enum System.Data.LoadOption  // 3 members stripped
enum System.Data.MissingMappingAction  // 3 members stripped
class System.Data.MissingPrimaryKeyException  // 4 members stripped
enum System.Data.ParameterDirection  // 4 members stripped
enum System.Data.SchemaType  // 2 members stripped
enum System.Data.SqlDbType  // 31 members stripped
class System.Data.StateChangeEventArgs  // 3 members stripped
delegate System.Data.StateChangeEventHandler  // 4 members stripped
class System.Data.StatementCompletedEventArgs  // 2 members stripped
delegate System.Data.StatementCompletedEventHandler  // 4 members stripped
enum System.Data.StatementType  // 5 members stripped
class System.Data.StrongTypingException  // 4 members stripped
enum System.Data.UpdateRowSource  // 4 members stripped
enum System.Data.UpdateStatus  // 4 members stripped
```

### `System.Data.Common`（33 个类型）

```text
enum System.Data.Common.CatalogLocation  // 2 members stripped
class System.Data.Common.DataAdapter  // 37 members stripped
class System.Data.Common.DataColumnMapping  // 9 members stripped
class System.Data.Common.DataColumnMappingCollection  // 28 members stripped
class System.Data.Common.DataTableMapping  // 12 members stripped
class System.Data.Common.DataTableMappingCollection  // 27 members stripped
class System.Data.Common.DbColumn  // 48 members stripped
class System.Data.Common.DbCommand  // 39 members stripped
class System.Data.Common.DbCommandBuilder  // 35 members stripped
class System.Data.Common.DbConnection  // 26 members stripped
class System.Data.Common.DbConnectionStringBuilder  // 25 members stripped
class System.Data.Common.DbDataAdapter  // 46 members stripped
class System.Data.Common.DbDataReader  // 53 members stripped
class System.Data.Common.DbDataReaderExtensions  // 2 members stripped
class System.Data.Common.DbDataRecord  // 27 members stripped
class System.Data.Common.DbDataSourceEnumerator  // 2 members stripped
class System.Data.Common.DbEnumerator  // 7 members stripped
class System.Data.Common.DbException  // 5 members stripped
class System.Data.Common.DbMetaDataCollectionNames  // 5 members stripped
class System.Data.Common.DbMetaDataColumnNames  // 43 members stripped
class System.Data.Common.DbParameter  // 24 members stripped
class System.Data.Common.DbParameterCollection  // 27 members stripped
class System.Data.Common.DbProviderFactory  // 9 members stripped
class System.Data.Common.DbProviderSpecificTypePropertyAttribute  // 2 members stripped
class System.Data.Common.DbTransaction  // 8 members stripped
enum System.Data.Common.GroupByBehavior  // 5 members stripped
interface System.Data.Common.IDbColumnSchemaGenerator  // 1 members stripped
enum System.Data.Common.IdentifierCase  // 3 members stripped
class System.Data.Common.RowUpdatedEventArgs  // 13 members stripped
class System.Data.Common.RowUpdatingEventArgs  // 12 members stripped
class System.Data.Common.SchemaTableColumn  // 17 members stripped
class System.Data.Common.SchemaTableOptionalColumn  // 14 members stripped
enum System.Data.Common.SupportedJoinOperators  // 5 members stripped
```

### `System.Data.SqlTypes`（3 个类型）

```text
class System.Data.SqlTypes.SqlAlreadyFilledException  // 3 members stripped
class System.Data.SqlTypes.SqlNotFilledException  // 3 members stripped
enum System.Data.SqlTypes.StorageState  // 3 members stripped
```

### `System.Diagnostics`（30 个类型）

```text
class System.Diagnostics.CorrelationManager  // 6 members stripped
class System.Diagnostics.DataReceivedEventArgs  // 1 members stripped
delegate System.Diagnostics.DataReceivedEventHandler  // 4 members stripped
class System.Diagnostics.Debug  // 35 members stripped
class System.Diagnostics.DebuggerStepperBoundaryAttribute  // 1 members stripped
class System.Diagnostics.DebuggerVisualizerAttribute  // 14 members stripped
class System.Diagnostics.DefaultTraceListener  // 9 members stripped
class System.Diagnostics.DelimitedListTraceListener  // 13 members stripped
class System.Diagnostics.EventTypeFilter  // 4 members stripped
class System.Diagnostics.FileVersionInfo  // 29 members stripped
class System.Diagnostics.ProcessModule  // 7 members stripped
enum System.Diagnostics.ProcessPriorityClass  // 6 members stripped
class System.Diagnostics.ProcessThread  // 17 members stripped
class System.Diagnostics.SourceFilter  // 4 members stripped
enum System.Diagnostics.SourceLevels  // 8 members stripped
class System.Diagnostics.SourceSwitch  // 6 members stripped
class System.Diagnostics.StackFrameExtensions  // 6 members stripped
class System.Diagnostics.SwitchAttribute  // 8 members stripped
class System.Diagnostics.TextWriterTraceListener  // 14 members stripped
enum System.Diagnostics.ThreadPriorityLevel  // 7 members stripped
enum System.Diagnostics.ThreadState  // 8 members stripped
enum System.Diagnostics.ThreadWaitReason  // 14 members stripped
class System.Diagnostics.Trace  // 42 members stripped
class System.Diagnostics.TraceEventCache  // 7 members stripped
enum System.Diagnostics.TraceEventType  // 10 members stripped
class System.Diagnostics.TraceFilter  // 2 members stripped
class System.Diagnostics.TraceListener  // 38 members stripped
class System.Diagnostics.TraceListenerCollection  // 16 members stripped
enum System.Diagnostics.TraceOptions  // 7 members stripped
class System.Diagnostics.TraceSource  // 18 members stripped
```

### `System.Diagnostics.CodeAnalysis`（1 个类型）

```text
class System.Diagnostics.CodeAnalysis.SuppressMessageAttribute  // 11 members stripped
```

### `System.Diagnostics.Contracts`（12 个类型）

```text
class System.Diagnostics.Contracts.ContractAbbreviatorAttribute  // 1 members stripped
class System.Diagnostics.Contracts.ContractArgumentValidatorAttribute  // 1 members stripped
class System.Diagnostics.Contracts.ContractClassAttribute  // 2 members stripped
class System.Diagnostics.Contracts.ContractClassForAttribute  // 2 members stripped
class System.Diagnostics.Contracts.ContractFailedEventArgs  // 9 members stripped
class System.Diagnostics.Contracts.ContractInvariantMethodAttribute  // 1 members stripped
class System.Diagnostics.Contracts.ContractOptionAttribute  // 6 members stripped
class System.Diagnostics.Contracts.ContractPublicPropertyNameAttribute  // 2 members stripped
class System.Diagnostics.Contracts.ContractReferenceAssemblyAttribute  // 1 members stripped
class System.Diagnostics.Contracts.ContractRuntimeIgnoredAttribute  // 1 members stripped
class System.Diagnostics.Contracts.ContractVerificationAttribute  // 2 members stripped
class System.Diagnostics.Contracts.PureAttribute  // 1 members stripped
```

### `System.Diagnostics.SymbolStore`（15 个类型）

```text
interface System.Diagnostics.SymbolStore.ISymbolBinder  // 1 members stripped
interface System.Diagnostics.SymbolStore.ISymbolBinder1  // 1 members stripped
interface System.Diagnostics.SymbolStore.ISymbolDocument  // 10 members stripped
interface System.Diagnostics.SymbolStore.ISymbolDocumentWriter  // 2 members stripped
interface System.Diagnostics.SymbolStore.ISymbolMethod  // 10 members stripped
interface System.Diagnostics.SymbolStore.ISymbolNamespace  // 3 members stripped
interface System.Diagnostics.SymbolStore.ISymbolReader  // 10 members stripped
interface System.Diagnostics.SymbolStore.ISymbolScope  // 7 members stripped
interface System.Diagnostics.SymbolStore.ISymbolVariable  // 9 members stripped
interface System.Diagnostics.SymbolStore.ISymbolWriter  // 20 members stripped
enum System.Diagnostics.SymbolStore.SymAddressKind  // 10 members stripped
class System.Diagnostics.SymbolStore.SymDocumentType  // 2 members stripped
class System.Diagnostics.SymbolStore.SymLanguageType  // 12 members stripped
class System.Diagnostics.SymbolStore.SymLanguageVendor  // 2 members stripped
struct System.Diagnostics.SymbolStore.SymbolToken  // 7 members stripped
```

### `System.Diagnostics.Tracing`（19 个类型）

```text
enum System.Diagnostics.Tracing.EventActivityOptions  // 4 members stripped
enum System.Diagnostics.Tracing.EventChannel  // 5 members stripped
enum System.Diagnostics.Tracing.EventCommand  // 4 members stripped
class System.Diagnostics.Tracing.EventCommandEventArgs  // 4 members stripped
class System.Diagnostics.Tracing.EventCounter  // 2 members stripped
class System.Diagnostics.Tracing.EventDataAttribute  // 3 members stripped
class System.Diagnostics.Tracing.EventFieldAttribute  // 5 members stripped
enum System.Diagnostics.Tracing.EventFieldFormat  // 7 members stripped
enum System.Diagnostics.Tracing.EventFieldTags  // 1 members stripped
class System.Diagnostics.Tracing.EventIgnoreAttribute  // 1 members stripped
class System.Diagnostics.Tracing.EventListener  // 9 members stripped
enum System.Diagnostics.Tracing.EventManifestOptions  // 5 members stripped
enum System.Diagnostics.Tracing.EventOpcode  // 11 members stripped
class System.Diagnostics.Tracing.EventSourceException  // 4 members stripped
struct System.Diagnostics.Tracing.EventSourceOptions  // 10 members stripped
enum System.Diagnostics.Tracing.EventSourceSettings  // 4 members stripped
enum System.Diagnostics.Tracing.EventTags  // 1 members stripped
enum System.Diagnostics.Tracing.EventTask  // 1 members stripped
class System.Diagnostics.Tracing.EventWrittenEventArgs  // 15 members stripped
```

### `System.Dynamic`（3 个类型）

```text
class System.Dynamic.CallInfo  // 6 members stripped
class System.Dynamic.DynamicObject  // 15 members stripped
interface System.Dynamic.IInvokeOnGetBinder  // 1 members stripped
```

### `System.Globalization`（16 个类型）

```text
enum System.Globalization.CalendarAlgorithmType  // 4 members stripped
enum System.Globalization.CalendarWeekRule  // 3 members stripped
class System.Globalization.ChineseLunisolarCalendar  // 7 members stripped
class System.Globalization.DaylightTime  // 4 members stripped
enum System.Globalization.DigitShapes  // 3 members stripped
class System.Globalization.EastAsianLunisolarCalendar  // 22 members stripped
class System.Globalization.GlobalizationExtensions  // 1 members stripped
class System.Globalization.HebrewCalendar  // 25 members stripped
class System.Globalization.JapaneseLunisolarCalendar  // 7 members stripped
class System.Globalization.JulianCalendar  // 25 members stripped
class System.Globalization.KoreanCalendar  // 26 members stripped
class System.Globalization.KoreanLunisolarCalendar  // 7 members stripped
class System.Globalization.PersianCalendar  // 25 members stripped
class System.Globalization.StringInfo  // 14 members stripped
class System.Globalization.TaiwanLunisolarCalendar  // 6 members stripped
class System.Globalization.TextElementEnumerator  // 5 members stripped
```

### `System.IO`（17 个类型）

```text
class System.IO.BufferedStream  // 23 members stripped
class System.IO.DriveInfo  // 13 members stripped
enum System.IO.DriveType  // 7 members stripped
class System.IO.ErrorEventArgs  // 2 members stripped
delegate System.IO.ErrorEventHandler  // 4 members stripped
class System.IO.FileSystemEventArgs  // 4 members stripped
delegate System.IO.FileSystemEventHandler  // 4 members stripped
class System.IO.FileSystemWatcher  // 39 members stripped
enum System.IO.HandleInheritability  // 2 members stripped
class System.IO.InternalBufferOverflowException  // 4 members stripped
class System.IO.InvalidDataException  // 3 members stripped
enum System.IO.NotifyFilters  // 8 members stripped
class System.IO.RenamedEventArgs  // 3 members stripped
delegate System.IO.RenamedEventHandler  // 4 members stripped
class System.IO.UnmanagedMemoryAccessor  // 40 members stripped
struct System.IO.WaitForChangedResult  // 8 members stripped
enum System.IO.WatcherChangeTypes  // 5 members stripped
```

### `System.IO.Compression`（6 个类型）

```text
enum System.IO.Compression.CompressionLevel  // 3 members stripped
class System.IO.Compression.ZipArchive  // 11 members stripped
class System.IO.Compression.ZipArchiveEntry  // 10 members stripped
enum System.IO.Compression.ZipArchiveMode  // 3 members stripped
class System.IO.Compression.ZipFile  // 8 members stripped
class System.IO.Compression.ZipFileExtensions  // 5 members stripped
```

### `System.IO.IsolatedStorage`（6 个类型）

```text
interface System.IO.IsolatedStorage.INormalizeForIsolatedStorage  // 1 members stripped
class System.IO.IsolatedStorage.IsolatedStorage  // 15 members stripped
class System.IO.IsolatedStorage.IsolatedStorageException  // 4 members stripped
class System.IO.IsolatedStorage.IsolatedStorageFile  // 43 members stripped
class System.IO.IsolatedStorage.IsolatedStorageFileStream  // 32 members stripped
enum System.IO.IsolatedStorage.IsolatedStorageScope  // 7 members stripped
```

### `System.IO.MemoryMappedFiles`（6 个类型）

```text
class System.IO.MemoryMappedFiles.MemoryMappedFile  // 24 members stripped
enum System.IO.MemoryMappedFiles.MemoryMappedFileAccess  // 6 members stripped
enum System.IO.MemoryMappedFiles.MemoryMappedFileOptions  // 2 members stripped
enum System.IO.MemoryMappedFiles.MemoryMappedFileRights  // 13 members stripped
class System.IO.MemoryMappedFiles.MemoryMappedViewAccessor  // 4 members stripped
class System.IO.MemoryMappedFiles.MemoryMappedViewStream  // 5 members stripped
```

### `System.IO.Pipes`（9 个类型）

```text
class System.IO.Pipes.AnonymousPipeClientStream  // 5 members stripped
class System.IO.Pipes.AnonymousPipeServerStream  // 11 members stripped
class System.IO.Pipes.NamedPipeClientStream  // 15 members stripped
class System.IO.Pipes.NamedPipeServerStream  // 16 members stripped
enum System.IO.Pipes.PipeDirection  // 3 members stripped
enum System.IO.Pipes.PipeOptions  // 3 members stripped
class System.IO.Pipes.PipeStream  // 36 members stripped
delegate System.IO.Pipes.PipeStreamImpersonationWorker  // 4 members stripped
enum System.IO.Pipes.PipeTransmissionMode  // 2 members stripped
```

### `System.Linq`（16 个类型）

```text
class System.Linq.EnumerableExecutor  // 1 members stripped
class System.Linq.EnumerableExecutor`1  // 1 members stripped
class System.Linq.EnumerableQuery  // 1 members stripped
class System.Linq.EnumerableQuery`1  // 3 members stripped
interface System.Linq.IOrderedQueryable  // 0 members stripped
interface System.Linq.IOrderedQueryable`1  // 0 members stripped
interface System.Linq.IQueryProvider  // 4 members stripped
interface System.Linq.IQueryable  // 3 members stripped
interface System.Linq.IQueryable`1  // 0 members stripped
class System.Linq.OrderedParallelQuery`1  // 1 members stripped
class System.Linq.ParallelEnumerable  // 203 members stripped
enum System.Linq.ParallelExecutionMode  // 2 members stripped
enum System.Linq.ParallelMergeOptions  // 4 members stripped
class System.Linq.ParallelQuery  // 0 members stripped
class System.Linq.ParallelQuery`1  // 1 members stripped
class System.Linq.Queryable  // 123 members stripped
```

### `System.Linq.Expressions`（3 个类型）

```text
class System.Linq.Expressions.DynamicExpression  // 19 members stripped
class System.Linq.Expressions.DynamicExpressionVisitor  // 2 members stripped
interface System.Linq.Expressions.IDynamicExpression  // 3 members stripped
```

### `System.Net`（41 个类型）

```text
delegate System.Net.AuthenticationSchemeSelector  // 4 members stripped
enum System.Net.AuthenticationSchemes  // 7 members stripped
class System.Net.DownloadDataCompletedEventArgs  // 1 members stripped
delegate System.Net.DownloadDataCompletedEventHandler  // 4 members stripped
class System.Net.DownloadProgressChangedEventArgs  // 2 members stripped
delegate System.Net.DownloadProgressChangedEventHandler  // 4 members stripped
class System.Net.DownloadStringCompletedEventArgs  // 1 members stripped
delegate System.Net.DownloadStringCompletedEventHandler  // 4 members stripped
class System.Net.GlobalProxySelection  // 4 members stripped
class System.Net.HttpListener  // 28 members stripped
delegate System.Net.HttpListener+ExtendedProtectionSelector  // 4 members stripped
class System.Net.HttpListenerBasicIdentity  // 2 members stripped
class System.Net.HttpListenerContext  // 7 members stripped
class System.Net.HttpListenerException  // 5 members stripped
class System.Net.HttpListenerPrefixCollection  // 10 members stripped
class System.Net.HttpListenerRequest  // 33 members stripped
class System.Net.HttpListenerResponse  // 32 members stripped
class System.Net.HttpListenerTimeoutManager  // 12 members stripped
enum System.Net.HttpResponseHeader  // 30 members stripped
interface System.Net.ICredentialsByHost  // 1 members stripped
interface System.Net.IWebProxyScript  // 3 members stripped
class System.Net.OpenReadCompletedEventArgs  // 1 members stripped
delegate System.Net.OpenReadCompletedEventHandler  // 4 members stripped
class System.Net.OpenWriteCompletedEventArgs  // 1 members stripped
delegate System.Net.OpenWriteCompletedEventHandler  // 4 members stripped
class System.Net.UploadDataCompletedEventArgs  // 1 members stripped
delegate System.Net.UploadDataCompletedEventHandler  // 4 members stripped
class System.Net.UploadFileCompletedEventArgs  // 1 members stripped
delegate System.Net.UploadFileCompletedEventHandler  // 4 members stripped
class System.Net.UploadProgressChangedEventArgs  // 4 members stripped
delegate System.Net.UploadProgressChangedEventHandler  // 4 members stripped
class System.Net.UploadStringCompletedEventArgs  // 1 members stripped
delegate System.Net.UploadStringCompletedEventHandler  // 4 members stripped
class System.Net.UploadValuesCompletedEventArgs  // 1 members stripped
delegate System.Net.UploadValuesCompletedEventHandler  // 4 members stripped
class System.Net.WebClient  // 135 members stripped
class System.Net.WebRequestMethods  // 0 members stripped
class System.Net.WebRequestMethods+File  // 2 members stripped
class System.Net.WebRequestMethods+Ftp  // 13 members stripped
class System.Net.WebRequestMethods+Http  // 6 members stripped
class System.Net.WebUtility  // 8 members stripped
```

### `System.Net.Cache`（3 个类型）

```text
enum System.Net.Cache.HttpCacheAgeControl  // 6 members stripped
enum System.Net.Cache.HttpRequestCacheLevel  // 9 members stripped
class System.Net.Cache.HttpRequestCachePolicy  // 12 members stripped
```

### `System.Net.Http`（19 个类型）

```text
class System.Net.Http.ByteArrayContent  // 5 members stripped
enum System.Net.Http.ClientCertificateOption  // 2 members stripped
class System.Net.Http.DelegatingHandler  // 6 members stripped
class System.Net.Http.FormUrlEncodedContent  // 1 members stripped
class System.Net.Http.HttpClient  // 42 members stripped
class System.Net.Http.HttpClientHandler  // 44 members stripped
enum System.Net.Http.HttpCompletionOption  // 2 members stripped
class System.Net.Http.HttpContent  // 14 members stripped
class System.Net.Http.HttpMessageHandler  // 4 members stripped
class System.Net.Http.HttpMessageInvoker  // 5 members stripped
class System.Net.Http.HttpMethod  // 15 members stripped
class System.Net.Http.HttpRequestException  // 3 members stripped
class System.Net.Http.HttpRequestMessage  // 16 members stripped
class System.Net.Http.HttpResponseMessage  // 18 members stripped
class System.Net.Http.MessageProcessingHandler  // 5 members stripped
class System.Net.Http.MultipartContent  // 8 members stripped
class System.Net.Http.MultipartFormDataContent  // 5 members stripped
class System.Net.Http.StreamContent  // 6 members stripped
class System.Net.Http.StringContent  // 3 members stripped
```

### `System.Net.Http.Headers`（25 个类型）

```text
class System.Net.Http.Headers.AuthenticationHeaderValue  // 9 members stripped
class System.Net.Http.Headers.CacheControlHeaderValue  // 35 members stripped
class System.Net.Http.Headers.ContentDispositionHeaderValue  // 24 members stripped
class System.Net.Http.Headers.ContentRangeHeaderValue  // 15 members stripped
class System.Net.Http.Headers.EntityTagHeaderValue  // 10 members stripped
class System.Net.Http.Headers.HttpContentHeaders  // 19 members stripped
class System.Net.Http.Headers.HttpHeaderValueCollection`1  // 11 members stripped
class System.Net.Http.Headers.HttpHeaders  // 12 members stripped
class System.Net.Http.Headers.HttpRequestHeaders  // 46 members stripped
class System.Net.Http.Headers.HttpResponseHeaders  // 28 members stripped
class System.Net.Http.Headers.MediaTypeHeaderValue  // 12 members stripped
class System.Net.Http.Headers.MediaTypeWithQualityHeaderValue  // 6 members stripped
class System.Net.Http.Headers.NameValueHeaderValue  // 11 members stripped
class System.Net.Http.Headers.NameValueWithParametersHeaderValue  // 9 members stripped
class System.Net.Http.Headers.ProductHeaderValue  // 9 members stripped
class System.Net.Http.Headers.ProductInfoHeaderValue  // 10 members stripped
class System.Net.Http.Headers.RangeConditionHeaderValue  // 10 members stripped
class System.Net.Http.Headers.RangeHeaderValue  // 10 members stripped
class System.Net.Http.Headers.RangeItemHeaderValue  // 6 members stripped
class System.Net.Http.Headers.RetryConditionHeaderValue  // 9 members stripped
class System.Net.Http.Headers.StringWithQualityHeaderValue  // 9 members stripped
class System.Net.Http.Headers.TransferCodingHeaderValue  // 9 members stripped
class System.Net.Http.Headers.TransferCodingWithQualityHeaderValue  // 6 members stripped
class System.Net.Http.Headers.ViaHeaderValue  // 12 members stripped
class System.Net.Http.Headers.WarningHeaderValue  // 11 members stripped
```

### `System.Net.Mail`（20 个类型）

```text
class System.Net.Mail.AlternateView  // 13 members stripped
class System.Net.Mail.AlternateViewCollection  // 5 members stripped
class System.Net.Mail.Attachment  // 14 members stripped
class System.Net.Mail.AttachmentBase  // 15 members stripped
class System.Net.Mail.AttachmentCollection  // 5 members stripped
enum System.Net.Mail.DeliveryNotificationOptions  // 5 members stripped
class System.Net.Mail.LinkedResource  // 11 members stripped
class System.Net.Mail.LinkedResourceCollection  // 5 members stripped
class System.Net.Mail.MailAddress  // 10 members stripped
class System.Net.Mail.MailAddressCollection  // 5 members stripped
class System.Net.Mail.MailMessage  // 37 members stripped
enum System.Net.Mail.MailPriority  // 3 members stripped
delegate System.Net.Mail.SendCompletedEventHandler  // 4 members stripped
class System.Net.Mail.SmtpClient  // 37 members stripped
enum System.Net.Mail.SmtpDeliveryFormat  // 2 members stripped
enum System.Net.Mail.SmtpDeliveryMethod  // 3 members stripped
class System.Net.Mail.SmtpException  // 9 members stripped
class System.Net.Mail.SmtpFailedRecipientException  // 9 members stripped
class System.Net.Mail.SmtpFailedRecipientsException  // 7 members stripped
enum System.Net.Mail.SmtpStatusCode  // 25 members stripped
```

### `System.Net.Mime`（8 个类型）

```text
class System.Net.Mime.ContentDisposition  // 20 members stripped
class System.Net.Mime.ContentType  // 14 members stripped
class System.Net.Mime.DispositionTypeNames  // 2 members stripped
class System.Net.Mime.MediaTypeNames  // 0 members stripped
class System.Net.Mime.MediaTypeNames+Application  // 5 members stripped
class System.Net.Mime.MediaTypeNames+Image  // 3 members stripped
class System.Net.Mime.MediaTypeNames+Text  // 4 members stripped
enum System.Net.Mime.TransferEncoding  // 5 members stripped
```

### `System.Net.NetworkInformation`（35 个类型）

```text
enum System.Net.NetworkInformation.DuplicateAddressDetectionState  // 5 members stripped
class System.Net.NetworkInformation.GatewayIPAddressInformation  // 2 members stripped
class System.Net.NetworkInformation.GatewayIPAddressInformationCollection  // 10 members stripped
class System.Net.NetworkInformation.IPAddressCollection  // 10 members stripped
class System.Net.NetworkInformation.IPAddressInformation  // 4 members stripped
class System.Net.NetworkInformation.IPAddressInformationCollection  // 9 members stripped
class System.Net.NetworkInformation.IPGlobalStatistics  // 23 members stripped
class System.Net.NetworkInformation.IPInterfaceStatistics  // 13 members stripped
enum System.Net.NetworkInformation.IPStatus  // 24 members stripped
class System.Net.NetworkInformation.IPv4InterfaceProperties  // 8 members stripped
class System.Net.NetworkInformation.IPv6InterfaceProperties  // 4 members stripped
class System.Net.NetworkInformation.IcmpV4Statistics  // 27 members stripped
class System.Net.NetworkInformation.IcmpV6Statistics  // 33 members stripped
class System.Net.NetworkInformation.MulticastIPAddressInformation  // 7 members stripped
class System.Net.NetworkInformation.MulticastIPAddressInformationCollection  // 10 members stripped
delegate System.Net.NetworkInformation.NetworkAddressChangedEventHandler  // 4 members stripped
delegate System.Net.NetworkInformation.NetworkAvailabilityChangedEventHandler  // 4 members stripped
class System.Net.NetworkInformation.NetworkAvailabilityEventArgs  // 1 members stripped
class System.Net.NetworkInformation.NetworkChange  // 4 members stripped
class System.Net.NetworkInformation.PhysicalAddress  // 7 members stripped
class System.Net.NetworkInformation.Ping  // 30 members stripped
class System.Net.NetworkInformation.PingCompletedEventArgs  // 1 members stripped
delegate System.Net.NetworkInformation.PingCompletedEventHandler  // 4 members stripped
class System.Net.NetworkInformation.PingException  // 3 members stripped
class System.Net.NetworkInformation.PingOptions  // 6 members stripped
class System.Net.NetworkInformation.PingReply  // 5 members stripped
enum System.Net.NetworkInformation.PrefixOrigin  // 5 members stripped
enum System.Net.NetworkInformation.ScopeLevel  // 8 members stripped
enum System.Net.NetworkInformation.SuffixOrigin  // 6 members stripped
class System.Net.NetworkInformation.TcpConnectionInformation  // 4 members stripped
enum System.Net.NetworkInformation.TcpState  // 13 members stripped
class System.Net.NetworkInformation.TcpStatistics  // 15 members stripped
class System.Net.NetworkInformation.UdpStatistics  // 6 members stripped
class System.Net.NetworkInformation.UnicastIPAddressInformation  // 9 members stripped
class System.Net.NetworkInformation.UnicastIPAddressInformationCollection  // 10 members stripped
```

### `System.Net.Security`（2 个类型）

```text
class System.Net.Security.NegotiateStream  // 59 members stripped
enum System.Net.Security.ProtectionLevel  // 3 members stripped
```

### `System.Net.Sockets`（6 个类型）

```text
enum System.Net.Sockets.ProtocolFamily  // 31 members stripped
class System.Net.Sockets.SendPacketsElement  // 11 members stripped
class System.Net.Sockets.SocketTaskExtensions  // 13 members stripped
class System.Net.Sockets.TcpListener  // 22 members stripped
class System.Net.Sockets.UdpClient  // 48 members stripped
struct System.Net.Sockets.UdpReceiveResult  // 8 members stripped
```

### `System.Net.WebSockets`（2 个类型）

```text
class System.Net.WebSockets.HttpListenerWebSocketContext  // 12 members stripped
class System.Net.WebSockets.WebSocketContext  // 13 members stripped
```

### `System.Numerics`（1 个类型）

```text
struct System.Numerics.Complex  // 59 members stripped
```

### `System.Reflection`（16 个类型）

```text
class System.Reflection.AssemblyAlgorithmIdAttribute  // 3 members stripped
class System.Reflection.AssemblyCultureAttribute  // 2 members stripped
class System.Reflection.AssemblyFlagsAttribute  // 5 members stripped
class System.Reflection.AssemblyKeyNameAttribute  // 2 members stripped
class System.Reflection.AssemblyNameProxy  // 2 members stripped
class System.Reflection.AssemblySignatureKeyAttribute  // 3 members stripped
class System.Reflection.AssemblyVersionAttribute  // 2 members stripped
enum System.Reflection.ImageFileMachine  // 4 members stripped
class System.Reflection.ManifestResourceInfo  // 4 members stripped
delegate System.Reflection.ModuleResolveEventHandler  // 4 members stripped
class System.Reflection.ObfuscateAssemblyAttribute  // 4 members stripped
class System.Reflection.ObfuscationAttribute  // 9 members stripped
enum System.Reflection.PortableExecutableKinds  // 6 members stripped
class System.Reflection.ReflectionContext  // 4 members stripped
enum System.Reflection.ResourceAttributes  // 2 members stripped
enum System.Reflection.ResourceLocation  // 3 members stripped
```

### `System.Reflection.Emit`（7 个类型）

```text
enum System.Reflection.Emit.FlowControl  // 9 members stripped
struct System.Reflection.Emit.OpCode  // 14 members stripped
enum System.Reflection.Emit.OpCodeType  // 6 members stripped
class System.Reflection.Emit.OpCodes  // 227 members stripped
enum System.Reflection.Emit.OperandType  // 18 members stripped
enum System.Reflection.Emit.PackingSize  // 9 members stripped
enum System.Reflection.Emit.StackBehaviour  // 29 members stripped
```

### `System.Resources`（3 个类型）

```text
interface System.Resources.IResourceWriter  // 5 members stripped
class System.Resources.MissingSatelliteAssemblyException  // 6 members stripped
class System.Resources.ResourceWriter  // 13 members stripped
```

### `System.Runtime`（6 个类型）

```text
class System.Runtime.AssemblyTargetedPatchBandAttribute  // 2 members stripped
enum System.Runtime.GCLargeObjectHeapCompactionMode  // 2 members stripped
enum System.Runtime.GCLatencyMode  // 5 members stripped
class System.Runtime.GCSettings  // 5 members stripped
class System.Runtime.MemoryFailPoint  // 2 members stripped
class System.Runtime.TargetedPatchingOptOutAttribute  // 2 members stripped
```

### `System.Runtime.CompilerServices`（39 个类型）

```text
class System.Runtime.CompilerServices.AccessedThroughPropertyAttribute  // 2 members stripped
class System.Runtime.CompilerServices.CallConvCdecl  // 1 members stripped
class System.Runtime.CompilerServices.CallConvFastcall  // 1 members stripped
class System.Runtime.CompilerServices.CallConvStdcall  // 1 members stripped
class System.Runtime.CompilerServices.CallConvThiscall  // 1 members stripped
class System.Runtime.CompilerServices.CallSiteHelpers  // 1 members stripped
class System.Runtime.CompilerServices.CallerLineNumberAttribute  // 1 members stripped
class System.Runtime.CompilerServices.CompilerGlobalScopeAttribute  // 1 members stripped
class System.Runtime.CompilerServices.CompilerMarshalOverride  // 0 members stripped
class System.Runtime.CompilerServices.ContractHelper  // 2 members stripped
class System.Runtime.CompilerServices.DebugInfoGenerator  // 3 members stripped
class System.Runtime.CompilerServices.DisablePrivateReflectionAttribute  // 1 members stripped
class System.Runtime.CompilerServices.DiscardableAttribute  // 1 members stripped
class System.Runtime.CompilerServices.DynamicAttribute  // 3 members stripped
class System.Runtime.CompilerServices.FixedAddressValueTypeAttribute  // 1 members stripped
class System.Runtime.CompilerServices.HasCopySemanticsAttribute  // 1 members stripped
class System.Runtime.CompilerServices.IUnknownConstantAttribute  // 2 members stripped
class System.Runtime.CompilerServices.IndexerNameAttribute  // 1 members stripped
class System.Runtime.CompilerServices.IsBoxed  // 0 members stripped
class System.Runtime.CompilerServices.IsByValue  // 0 members stripped
class System.Runtime.CompilerServices.IsConst  // 0 members stripped
class System.Runtime.CompilerServices.IsCopyConstructed  // 0 members stripped
class System.Runtime.CompilerServices.IsExplicitlyDereferenced  // 0 members stripped
class System.Runtime.CompilerServices.IsImplicitlyDereferenced  // 0 members stripped
class System.Runtime.CompilerServices.IsJitIntrinsic  // 0 members stripped
class System.Runtime.CompilerServices.IsLong  // 0 members stripped
class System.Runtime.CompilerServices.IsPinned  // 0 members stripped
class System.Runtime.CompilerServices.IsSignUnspecifiedByte  // 0 members stripped
class System.Runtime.CompilerServices.IsUdtReturn  // 0 members stripped
enum System.Runtime.CompilerServices.MethodCodeType  // 4 members stripped
class System.Runtime.CompilerServices.MethodImplAttribute  // 5 members stripped
enum System.Runtime.CompilerServices.MethodImplOptions  // 8 members stripped
class System.Runtime.CompilerServices.NativeCppClassAttribute  // 1 members stripped
class System.Runtime.CompilerServices.ReferenceAssemblyAttribute  // 3 members stripped
class System.Runtime.CompilerServices.RequiredAttributeAttribute  // 2 members stripped
class System.Runtime.CompilerServices.ScopelessEnumAttribute  // 1 members stripped
class System.Runtime.CompilerServices.SpecialNameAttribute  // 1 members stripped
class System.Runtime.CompilerServices.SuppressIldasmAttribute  // 1 members stripped
class System.Runtime.CompilerServices.TypeForwardedToAttribute  // 2 members stripped
```

### `System.Runtime.InteropServices`（35 个类型）

```text
class System.Runtime.InteropServices.AllowReversePInvokeCallsAttribute  // 1 members stripped
enum System.Runtime.InteropServices.Architecture  // 4 members stripped
struct System.Runtime.InteropServices.ArrayWithOffset  // 8 members stripped
class System.Runtime.InteropServices.BestFitMappingAttribute  // 3 members stripped
class System.Runtime.InteropServices.CoClassAttribute  // 2 members stripped
class System.Runtime.InteropServices.ComAliasNameAttribute  // 2 members stripped
class System.Runtime.InteropServices.ComAwareEventInfo  // 13 members stripped
class System.Runtime.InteropServices.ComConversionLossAttribute  // 1 members stripped
class System.Runtime.InteropServices.ComEventInterfaceAttribute  // 3 members stripped
class System.Runtime.InteropServices.ComEventsHelper  // 2 members stripped
class System.Runtime.InteropServices.ComRegisterFunctionAttribute  // 1 members stripped
class System.Runtime.InteropServices.ComSourceInterfacesAttribute  // 6 members stripped
class System.Runtime.InteropServices.ComUnregisterFunctionAttribute  // 1 members stripped
class System.Runtime.InteropServices.CriticalHandle  // 11 members stripped
class System.Runtime.InteropServices.CurrencyWrapper  // 3 members stripped
enum System.Runtime.InteropServices.CustomQueryInterfaceResult  // 3 members stripped
class System.Runtime.InteropServices.DefaultCharSetAttribute  // 2 members stripped
class System.Runtime.InteropServices.DefaultParameterValueAttribute  // 2 members stripped
class System.Runtime.InteropServices.DispIdAttribute  // 2 members stripped
class System.Runtime.InteropServices.DispatchWrapper  // 2 members stripped
class System.Runtime.InteropServices.HandleCollector  // 8 members stripped
interface System.Runtime.InteropServices.ICustomAdapter  // 1 members stripped
interface System.Runtime.InteropServices.ICustomFactory  // 1 members stripped
interface System.Runtime.InteropServices.ICustomQueryInterface  // 1 members stripped
class System.Runtime.InteropServices.LCIDConversionAttribute  // 2 members stripped
struct System.Runtime.InteropServices.OSPlatform  // 10 members stripped
class System.Runtime.InteropServices.PrimaryInteropAssemblyAttribute  // 3 members stripped
class System.Runtime.InteropServices.ProgIdAttribute  // 2 members stripped
class System.Runtime.InteropServices.RuntimeEnvironment  // 6 members stripped
class System.Runtime.InteropServices.RuntimeInformation  // 5 members stripped
class System.Runtime.InteropServices.SEHException  // 5 members stripped
class System.Runtime.InteropServices.SafeArrayRankMismatchException  // 4 members stripped
class System.Runtime.InteropServices.TypeIdentifierAttribute  // 4 members stripped
class System.Runtime.InteropServices.UnknownWrapper  // 2 members stripped
class System.Runtime.InteropServices.VariantWrapper  // 2 members stripped
```

### `System.Runtime.InteropServices.ComTypes`（57 个类型）

```text
enum System.Runtime.InteropServices.ComTypes.ADVF  // 7 members stripped
struct System.Runtime.InteropServices.ComTypes.BINDPTR  // 3 members stripped
struct System.Runtime.InteropServices.ComTypes.BIND_OPTS  // 4 members stripped
enum System.Runtime.InteropServices.ComTypes.CALLCONV  // 10 members stripped
struct System.Runtime.InteropServices.ComTypes.CONNECTDATA  // 2 members stripped
enum System.Runtime.InteropServices.ComTypes.DATADIR  // 2 members stripped
enum System.Runtime.InteropServices.ComTypes.DESCKIND  // 6 members stripped
struct System.Runtime.InteropServices.ComTypes.DISPPARAMS  // 4 members stripped
enum System.Runtime.InteropServices.ComTypes.DVASPECT  // 4 members stripped
struct System.Runtime.InteropServices.ComTypes.ELEMDESC  // 2 members stripped
struct System.Runtime.InteropServices.ComTypes.ELEMDESC+DESCUNION  // 2 members stripped
struct System.Runtime.InteropServices.ComTypes.EXCEPINFO  // 9 members stripped
struct System.Runtime.InteropServices.ComTypes.FILETIME  // 2 members stripped
struct System.Runtime.InteropServices.ComTypes.FORMATETC  // 5 members stripped
struct System.Runtime.InteropServices.ComTypes.FUNCDESC  // 12 members stripped
enum System.Runtime.InteropServices.ComTypes.FUNCFLAGS  // 13 members stripped
enum System.Runtime.InteropServices.ComTypes.FUNCKIND  // 5 members stripped
interface System.Runtime.InteropServices.ComTypes.IAdviseSink  // 5 members stripped
interface System.Runtime.InteropServices.ComTypes.IBindCtx  // 10 members stripped
interface System.Runtime.InteropServices.ComTypes.IConnectionPoint  // 5 members stripped
interface System.Runtime.InteropServices.ComTypes.IConnectionPointContainer  // 2 members stripped
struct System.Runtime.InteropServices.ComTypes.IDLDESC  // 2 members stripped
enum System.Runtime.InteropServices.ComTypes.IDLFLAG  // 5 members stripped
interface System.Runtime.InteropServices.ComTypes.IDataObject  // 9 members stripped
interface System.Runtime.InteropServices.ComTypes.IEnumConnectionPoints  // 4 members stripped
interface System.Runtime.InteropServices.ComTypes.IEnumConnections  // 4 members stripped
interface System.Runtime.InteropServices.ComTypes.IEnumFORMATETC  // 4 members stripped
interface System.Runtime.InteropServices.ComTypes.IEnumMoniker  // 4 members stripped
interface System.Runtime.InteropServices.ComTypes.IEnumSTATDATA  // 4 members stripped
interface System.Runtime.InteropServices.ComTypes.IEnumString  // 4 members stripped
interface System.Runtime.InteropServices.ComTypes.IEnumVARIANT  // 4 members stripped
enum System.Runtime.InteropServices.ComTypes.IMPLTYPEFLAGS  // 4 members stripped
interface System.Runtime.InteropServices.ComTypes.IMoniker  // 20 members stripped
enum System.Runtime.InteropServices.ComTypes.INVOKEKIND  // 4 members stripped
interface System.Runtime.InteropServices.ComTypes.IPersistFile  // 6 members stripped
interface System.Runtime.InteropServices.ComTypes.IRunningObjectTable  // 7 members stripped
interface System.Runtime.InteropServices.ComTypes.IStream  // 11 members stripped
interface System.Runtime.InteropServices.ComTypes.ITypeComp  // 2 members stripped
interface System.Runtime.InteropServices.ComTypes.ITypeInfo2  // 34 members stripped
interface System.Runtime.InteropServices.ComTypes.ITypeLib2  // 14 members stripped
enum System.Runtime.InteropServices.ComTypes.LIBFLAGS  // 4 members stripped
struct System.Runtime.InteropServices.ComTypes.PARAMDESC  // 2 members stripped
enum System.Runtime.InteropServices.ComTypes.PARAMFLAG  // 8 members stripped
struct System.Runtime.InteropServices.ComTypes.STATDATA  // 4 members stripped
struct System.Runtime.InteropServices.ComTypes.STATSTG  // 11 members stripped
struct System.Runtime.InteropServices.ComTypes.STGMEDIUM  // 3 members stripped
enum System.Runtime.InteropServices.ComTypes.SYSKIND  // 4 members stripped
enum System.Runtime.InteropServices.ComTypes.TYMED  // 8 members stripped
struct System.Runtime.InteropServices.ComTypes.TYPEATTR  // 19 members stripped
struct System.Runtime.InteropServices.ComTypes.TYPEDESC  // 2 members stripped
enum System.Runtime.InteropServices.ComTypes.TYPEFLAGS  // 15 members stripped
enum System.Runtime.InteropServices.ComTypes.TYPEKIND  // 9 members stripped
struct System.Runtime.InteropServices.ComTypes.TYPELIBATTR  // 6 members stripped
struct System.Runtime.InteropServices.ComTypes.VARDESC  // 6 members stripped
struct System.Runtime.InteropServices.ComTypes.VARDESC+DESCUNION  // 2 members stripped
enum System.Runtime.InteropServices.ComTypes.VARFLAGS  // 13 members stripped
enum System.Runtime.InteropServices.ComTypes.VARKIND  // 4 members stripped
```

### `System.Runtime.Serialization`（21 个类型）

```text
class System.Runtime.Serialization.CollectionDataContractAttribute  // 19 members stripped
class System.Runtime.Serialization.ContractNamespaceAttribute  // 4 members stripped
class System.Runtime.Serialization.DataContractResolver  // 3 members stripped
class System.Runtime.Serialization.DataContractSerializer  // 27 members stripped
class System.Runtime.Serialization.DataContractSerializerExtensions  // 2 members stripped
class System.Runtime.Serialization.DataContractSerializerSettings  // 17 members stripped
class System.Runtime.Serialization.DateTimeFormat  // 6 members stripped
enum System.Runtime.Serialization.EmitTypeInformation  // 3 members stripped
class System.Runtime.Serialization.ExportOptions  // 2 members stripped
class System.Runtime.Serialization.ExtensionDataObject  // 0 members stripped
class System.Runtime.Serialization.Formatter  // 32 members stripped
interface System.Runtime.Serialization.IExtensibleDataObject  // 2 members stripped
interface System.Runtime.Serialization.IFormatter  // 8 members stripped
interface System.Runtime.Serialization.ISerializationSurrogateProvider  // 3 members stripped
class System.Runtime.Serialization.InvalidDataContractException  // 4 members stripped
class System.Runtime.Serialization.KnownTypeAttribute  // 4 members stripped
class System.Runtime.Serialization.SurrogateSelector  // 6 members stripped
class System.Runtime.Serialization.XPathQueryGenerator  // 2 members stripped
class System.Runtime.Serialization.XmlObjectSerializer  // 17 members stripped
class System.Runtime.Serialization.XmlSerializableServices  // 3 members stripped
class System.Runtime.Serialization.XsdDataContractExporter  // 14 members stripped
```

### `System.Runtime.Serialization.Json`（5 个类型）

```text
class System.Runtime.Serialization.Json.DataContractJsonSerializer  // 30 members stripped
class System.Runtime.Serialization.Json.DataContractJsonSerializerSettings  // 17 members stripped
interface System.Runtime.Serialization.Json.IXmlJsonReaderInitializer  // 2 members stripped
interface System.Runtime.Serialization.Json.IXmlJsonWriterInitializer  // 1 members stripped
class System.Runtime.Serialization.Json.JsonReaderWriterFactory  // 10 members stripped
```

### `System.Runtime.Versioning`（7 个类型）

```text
class System.Runtime.Versioning.ComponentGuaranteesAttribute  // 2 members stripped
enum System.Runtime.Versioning.ComponentGuaranteesOptions  // 4 members stripped
class System.Runtime.Versioning.FrameworkName  // 13 members stripped
class System.Runtime.Versioning.ResourceConsumptionAttribute  // 4 members stripped
class System.Runtime.Versioning.ResourceExposureAttribute  // 2 members stripped
enum System.Runtime.Versioning.ResourceScope  // 7 members stripped
class System.Runtime.Versioning.VersioningHelper  // 2 members stripped
```

### `System.Security`（11 个类型）

```text
class System.Security.AllowPartiallyTrustedCallersAttribute  // 3 members stripped
enum System.Security.PartialTrustVisibilityLevel  // 2 members stripped
class System.Security.SecureStringMarshal  // 4 members stripped
class System.Security.SecurityCriticalAttribute  // 3 members stripped
enum System.Security.SecurityCriticalScope  // 2 members stripped
enum System.Security.SecurityRuleSet  // 3 members stripped
class System.Security.SecurityRulesAttribute  // 4 members stripped
class System.Security.SecuritySafeCriticalAttribute  // 1 members stripped
class System.Security.SecurityTransparentAttribute  // 1 members stripped
class System.Security.SecurityTreatAsSafeAttribute  // 1 members stripped
class System.Security.SuppressUnmanagedCodeSecurityAttribute  // 1 members stripped
```

### `System.Security.Authentication`（4 个类型）

```text
enum System.Security.Authentication.CipherAlgorithmType  // 10 members stripped
enum System.Security.Authentication.ExchangeAlgorithmType  // 4 members stripped
enum System.Security.Authentication.HashAlgorithmType  // 3 members stripped
class System.Security.Authentication.InvalidCredentialException  // 4 members stripped
```

### `System.Security.Authentication.ExtendedProtection`（7 个类型）

```text
class System.Security.Authentication.ExtendedProtection.ChannelBinding  // 3 members stripped
enum System.Security.Authentication.ExtendedProtection.ChannelBindingKind  // 3 members stripped
class System.Security.Authentication.ExtendedProtection.ExtendedProtectionPolicy  // 11 members stripped
class System.Security.Authentication.ExtendedProtection.ExtendedProtectionPolicyTypeConverter  // 3 members stripped
enum System.Security.Authentication.ExtendedProtection.PolicyEnforcement  // 3 members stripped
enum System.Security.Authentication.ExtendedProtection.ProtectionScenario  // 2 members stripped
class System.Security.Authentication.ExtendedProtection.ServiceNameCollection  // 4 members stripped
```

### `System.Security.Claims`（2 个类型）

```text
class System.Security.Claims.ClaimTypes  // 54 members stripped
class System.Security.Claims.ClaimValueTypes  // 27 members stripped
```

### `System.Security.Cryptography`（32 个类型）

```text
class System.Security.Cryptography.AsnEncodedDataCollection  // 10 members stripped
class System.Security.Cryptography.AsnEncodedDataEnumerator  // 3 members stripped
class System.Security.Cryptography.AsymmetricKeyExchangeDeformatter  // 5 members stripped
class System.Security.Cryptography.AsymmetricKeyExchangeFormatter  // 5 members stripped
class System.Security.Cryptography.CspKeyContainerInfo  // 13 members stripped
struct System.Security.Cryptography.ECCurve  // 19 members stripped
enum System.Security.Cryptography.ECCurve+ECCurveType  // 6 members stripped
class System.Security.Cryptography.ECCurve+NamedCurves  // 17 members stripped
class System.Security.Cryptography.ECDiffieHellmanPublicKey  // 5 members stripped
class System.Security.Cryptography.ECDsa  // 21 members stripped
struct System.Security.Cryptography.ECParameters  // 4 members stripped
struct System.Security.Cryptography.ECPoint  // 2 members stripped
class System.Security.Cryptography.FromBase64Transform  // 12 members stripped
enum System.Security.Cryptography.FromBase64TransformMode  // 2 members stripped
interface System.Security.Cryptography.ICspAsymmetricAlgorithm  // 3 members stripped
class System.Security.Cryptography.IncrementalHash  // 7 members stripped
enum System.Security.Cryptography.KeyNumber  // 2 members stripped
class System.Security.Cryptography.MaskGenerationMethod  // 2 members stripped
class System.Security.Cryptography.PKCS1MaskGenerationMethod  // 4 members stripped
class System.Security.Cryptography.PasswordDeriveBytes  // 18 members stripped
class System.Security.Cryptography.RSAEncryptionPadding  // 14 members stripped
enum System.Security.Cryptography.RSAEncryptionPaddingMode  // 2 members stripped
class System.Security.Cryptography.RSAOAEPKeyExchangeDeformatter  // 6 members stripped
class System.Security.Cryptography.RSAOAEPKeyExchangeFormatter  // 10 members stripped
class System.Security.Cryptography.RSAPKCS1KeyExchangeDeformatter  // 8 members stripped
class System.Security.Cryptography.RSAPKCS1KeyExchangeFormatter  // 8 members stripped
class System.Security.Cryptography.RSASignaturePadding  // 9 members stripped
enum System.Security.Cryptography.RSASignaturePaddingMode  // 2 members stripped
class System.Security.Cryptography.SHA256CryptoServiceProvider  // 5 members stripped
class System.Security.Cryptography.SHA384CryptoServiceProvider  // 5 members stripped
class System.Security.Cryptography.SHA512CryptoServiceProvider  // 5 members stripped
class System.Security.Cryptography.ToBase64Transform  // 11 members stripped
```

### `System.Security.Cryptography.X509Certificates`（2 个类型）

```text
class System.Security.Cryptography.X509Certificates.ECDsaCertificateExtensions  // 2 members stripped
enum System.Security.Cryptography.X509Certificates.X509IncludeOption  // 4 members stripped
```

### `System.Threading`（16 个类型）

```text
class System.Threading.Barrier  // 17 members stripped
class System.Threading.BarrierPostPhaseException  // 5 members stripped
class System.Threading.CountdownEvent  // 21 members stripped
class System.Threading.HostExecutionContext  // 7 members stripped
class System.Threading.HostExecutionContextManager  // 4 members stripped
delegate System.Threading.IOCompletionCallback  // 4 members stripped
struct System.Threading.LockCookie  // 5 members stripped
class System.Threading.Overlapped  // 19 members stripped
class System.Threading.PreAllocatedOverlapped  // 2 members stripped
class System.Threading.Semaphore  // 7 members stripped
class System.Threading.ThreadExceptionEventArgs  // 2 members stripped
delegate System.Threading.ThreadExceptionEventHandler  // 4 members stripped
class System.Threading.ThreadLocal`1  // 12 members stripped
class System.Threading.ThreadPoolBoundHandle  // 7 members stripped
class System.Threading.ThreadStartException  // 0 members stripped
class System.Threading.WaitHandleExtensions  // 2 members stripped
```

### `System.Threading.Tasks`（6 个类型）

```text
class System.Threading.Tasks.ConcurrentExclusiveSchedulerPair  // 8 members stripped
class System.Threading.Tasks.Parallel  // 34 members stripped
struct System.Threading.Tasks.ParallelLoopResult  // 2 members stripped
class System.Threading.Tasks.ParallelLoopState  // 6 members stripped
class System.Threading.Tasks.ParallelOptions  // 7 members stripped
class System.Threading.Tasks.TaskExtensions  // 2 members stripped
```

### `System.Timers`（4 个类型）

```text
class System.Timers.ElapsedEventArgs  // 1 members stripped
delegate System.Timers.ElapsedEventHandler  // 4 members stripped
class System.Timers.Timer  // 20 members stripped
class System.Timers.TimersDescriptionAttribute  // 2 members stripped
```

### `System.Transactions`（34 个类型）

```text
class System.Transactions.CommittableTransaction  // 6 members stripped
enum System.Transactions.DependentCloneOption  // 2 members stripped
class System.Transactions.DependentTransaction  // 1 members stripped
class System.Transactions.Enlistment  // 1 members stripped
enum System.Transactions.EnlistmentOptions  // 2 members stripped
enum System.Transactions.EnterpriseServicesInteropOption  // 3 members stripped
delegate System.Transactions.HostCurrentTransactionCallback  // 4 members stripped
interface System.Transactions.IDtcTransaction  // 3 members stripped
interface System.Transactions.IEnlistmentNotification  // 4 members stripped
interface System.Transactions.IPromotableSinglePhaseNotification  // 3 members stripped
interface System.Transactions.ISimpleTransactionSuperior  // 1 members stripped
interface System.Transactions.ISinglePhaseNotification  // 1 members stripped
interface System.Transactions.ITransactionPromoter  // 1 members stripped
enum System.Transactions.IsolationLevel  // 7 members stripped
class System.Transactions.PreparingEnlistment  // 4 members stripped
class System.Transactions.SinglePhaseEnlistment  // 5 members stripped
class System.Transactions.SubordinateTransaction  // 1 members stripped
class System.Transactions.Transaction  // 25 members stripped
class System.Transactions.TransactionAbortedException  // 4 members stripped
delegate System.Transactions.TransactionCompletedEventHandler  // 4 members stripped
class System.Transactions.TransactionEventArgs  // 2 members stripped
class System.Transactions.TransactionException  // 4 members stripped
class System.Transactions.TransactionInDoubtException  // 4 members stripped
class System.Transactions.TransactionInformation  // 4 members stripped
class System.Transactions.TransactionInterop  // 8 members stripped
class System.Transactions.TransactionManager  // 8 members stripped
class System.Transactions.TransactionManagerCommunicationException  // 4 members stripped
struct System.Transactions.TransactionOptions  // 8 members stripped
class System.Transactions.TransactionPromotionException  // 4 members stripped
class System.Transactions.TransactionScope  // 16 members stripped
enum System.Transactions.TransactionScopeAsyncFlowOption  // 2 members stripped
enum System.Transactions.TransactionScopeOption  // 3 members stripped
delegate System.Transactions.TransactionStartedEventHandler  // 4 members stripped
enum System.Transactions.TransactionStatus  // 4 members stripped
```

### `System.Web`（1 个类型）

```text
class System.Web.HttpUtility  // 31 members stripped
```

### `System.Windows.Input`（1 个类型）

```text
interface System.Windows.Input.ICommand  // 4 members stripped
```

### `System.Xml`（20 个类型）

```text
interface System.Xml.IFragmentCapableXmlDictionaryWriter  // 4 members stripped
interface System.Xml.IHasXmlNode  // 1 members stripped
interface System.Xml.IStreamProvider  // 2 members stripped
interface System.Xml.IXmlBinaryReaderInitializer  // 2 members stripped
interface System.Xml.IXmlBinaryWriterInitializer  // 1 members stripped
interface System.Xml.IXmlDictionary  // 3 members stripped
interface System.Xml.IXmlTextReaderInitializer  // 2 members stripped
interface System.Xml.IXmlTextWriterInitializer  // 1 members stripped
delegate System.Xml.OnXmlDictionaryReaderClose  // 4 members stripped
class System.Xml.UniqueId  // 16 members stripped
class System.Xml.XmlBinaryReaderSession  // 6 members stripped
class System.Xml.XmlBinaryWriterSession  // 3 members stripped
class System.Xml.XmlDictionary  // 7 members stripped
class System.Xml.XmlDictionaryReader  // 124 members stripped
enum System.Xml.XmlDictionaryReaderQuotaTypes  // 5 members stripped
class System.Xml.XmlDictionaryReaderQuotas  // 14 members stripped
class System.Xml.XmlDictionaryString  // 6 members stripped
class System.Xml.XmlDictionaryWriter  // 58 members stripped
enum System.Xml.XmlNodeOrder  // 4 members stripped
class System.Xml.XmlSecureResolver  // 5 members stripped
```

### `System.Xml.Linq`（4 个类型）

```text
class System.Xml.Linq.Extensions  // 18 members stripped
enum System.Xml.Linq.ReaderOptions  // 2 members stripped
class System.Xml.Linq.XNodeDocumentOrderComparer  // 2 members stripped
class System.Xml.Linq.XNodeEqualityComparer  // 3 members stripped
```

### `System.Xml.Resolvers`（2 个类型）

```text
enum System.Xml.Resolvers.XmlKnownDtds  // 4 members stripped
class System.Xml.Resolvers.XmlPreloadedResolver  // 16 members stripped
```

### `System.Xml.Schema`（1 个类型）

```text
class System.Xml.Schema.Extensions  // 8 members stripped
```

### `System.Xml.Serialization`（21 个类型）

```text
enum System.Xml.Serialization.CodeGenerationOptions  // 6 members stripped
class System.Xml.Serialization.CodeIdentifiers  // 14 members stripped
class System.Xml.Serialization.ImportContext  // 4 members stripped
class System.Xml.Serialization.SoapAttributeAttribute  // 8 members stripped
class System.Xml.Serialization.SoapAttributeOverrides  // 5 members stripped
class System.Xml.Serialization.SoapAttributes  // 14 members stripped
class System.Xml.Serialization.SoapElementAttribute  // 8 members stripped
class System.Xml.Serialization.SoapEnumAttribute  // 4 members stripped
class System.Xml.Serialization.SoapIgnoreAttribute  // 1 members stripped
class System.Xml.Serialization.SoapIncludeAttribute  // 3 members stripped
class System.Xml.Serialization.SoapReflectionImporter  // 12 members stripped
class System.Xml.Serialization.SoapSchemaMember  // 5 members stripped
class System.Xml.Serialization.SoapTypeAttribute  // 9 members stripped
struct System.Xml.Serialization.XmlDeserializationEvents  // 8 members stripped
enum System.Xml.Serialization.XmlMappingAccess  // 3 members stripped
class System.Xml.Serialization.XmlSchemaEnumerator  // 4 members stripped
class System.Xml.Serialization.XmlSchemaExporter  // 7 members stripped
class System.Xml.Serialization.XmlSchemaImporter  // 13 members stripped
class System.Xml.Serialization.XmlSchemas  // 23 members stripped
class System.Xml.Serialization.XmlSerializerAssemblyAttribute  // 7 members stripped
class System.Xml.Serialization.XmlSerializerVersionAttribute  // 10 members stripped
```

### `System.Xml.XPath`（8 个类型）

```text
class System.Xml.XPath.Extensions  // 8 members stripped
interface System.Xml.XPath.IXPathNavigable  // 1 members stripped
class System.Xml.XPath.XDocumentExtensions  // 1 members stripped
class System.Xml.XPath.XPathExpression  // 9 members stripped
class System.Xml.XPath.XPathNodeIterator  // 7 members stripped
enum System.Xml.XPath.XmlCaseOrder  // 3 members stripped
enum System.Xml.XPath.XmlDataType  // 2 members stripped
enum System.Xml.XPath.XmlSortOrder  // 2 members stripped
```

### `System.Xml.Xsl`（11 个类型）

```text
interface System.Xml.Xsl.IXsltContextFunction  // 5 members stripped
interface System.Xml.Xsl.IXsltContextVariable  // 4 members stripped
class System.Xml.Xsl.XslCompiledTransform  // 26 members stripped
class System.Xml.Xsl.XslTransform  // 28 members stripped
class System.Xml.Xsl.XsltArgumentList  // 10 members stripped
class System.Xml.Xsl.XsltCompileException  // 6 members stripped
class System.Xml.Xsl.XsltContext  // 7 members stripped
class System.Xml.Xsl.XsltException  // 9 members stripped
class System.Xml.Xsl.XsltMessageEncounteredEventArgs  // 2 members stripped
delegate System.Xml.Xsl.XsltMessageEncounteredEventHandler  // 4 members stripped
class System.Xml.Xsl.XsltSettings  // 8 members stripped
```

---

## 二、存活类型上被裁剪的成员与重载（699 个类型，5,339 个成员）

### `System`（100 个类型）

```text
class System.AccessViolationException  [mscorlib.dll | kept 2/4, stripped 2]
  - [Ctor] .ctor(System.String message)
  - [Ctor] .ctor(System.String message, System.Exception innerException)

delegate System.Action`10  [System.Core.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 arg1, !1 arg2, !2 arg3, !3 arg4, !4 arg5, !5 arg6, !6 arg7, !7 arg8, !8 arg9, !9 arg10, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

delegate System.Action`11  [System.Core.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 arg1, !1 arg2, !2 arg3, !3 arg4, !4 arg5, !5 arg6, !6 arg7, !7 arg8, !8 arg9, !9 arg10, !10 arg11, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

delegate System.Action`12  [System.Core.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 arg1, !1 arg2, !2 arg3, !3 arg4, !4 arg5, !5 arg6, !6 arg7, !7 arg8, !8 arg9, !9 arg10, !10 arg11, !11 arg12, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

delegate System.Action`13  [System.Core.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 arg1, !1 arg2, !2 arg3, !3 arg4, !4 arg5, !5 arg6, !6 arg7, !7 arg8, !8 arg9, !9 arg10, !10 arg11, !11 arg12, !12 arg13, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

delegate System.Action`14  [System.Core.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 arg1, !1 arg2, !2 arg3, !3 arg4, !4 arg5, !5 arg6, !6 arg7, !7 arg8, !8 arg9, !9 arg10, !10 arg11, !11 arg12, !12 arg13, !13 arg14, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

delegate System.Action`15  [System.Core.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 arg1, !1 arg2, !2 arg3, !3 arg4, !4 arg5, !5 arg6, !6 arg7, !7 arg8, !8 arg9, !9 arg10, !10 arg11, !11 arg12, !12 arg13, !13 arg14, !14 arg15, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

delegate System.Action`16  [System.Core.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 arg1, !1 arg2, !2 arg3, !3 arg4, !4 arg5, !5 arg6, !6 arg7, !7 arg8, !8 arg9, !9 arg10, !10 arg11, !11 arg12, !12 arg13, !13 arg14, !14 arg15, !15 arg16, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

delegate System.Action`5  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 arg1, !1 arg2, !2 arg3, !3 arg4, !4 arg5, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

delegate System.Action`6  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 arg1, !1 arg2, !2 arg3, !3 arg4, !4 arg5, !5 arg6, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

delegate System.Action`7  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 arg1, !1 arg2, !2 arg3, !3 arg4, !4 arg5, !5 arg6, !6 arg7, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

delegate System.Action`8  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 arg1, !1 arg2, !2 arg3, !3 arg4, !4 arg5, !5 arg6, !6 arg7, !7 arg8, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

delegate System.Action`9  [System.Core.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 arg1, !1 arg2, !2 arg3, !3 arg4, !4 arg5, !5 arg6, !6 arg7, !7 arg8, !8 arg9, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.AppContext  [mscorlib.dll | kept 1/5, stripped 4]
  - [PropertyAccessor] static System.String get_BaseDirectory()
  - [PropertyAccessor] static System.String get_TargetFrameworkName()
  - [Method] static System.Object GetData(System.String name)
  - [Method] static System.Void SetSwitch(System.String switchName, System.Boolean isEnabled)

class System.AppDomain  [mscorlib.dll | kept 18/66, stripped 48]
  - [PropertyAccessor] System.String get_BaseDirectory()
  - [PropertyAccessor] System.String get_DynamicDirectory()
  - [PropertyAccessor] System.String get_FriendlyName()
  - [PropertyAccessor] System.Int32 get_Id()
  - [PropertyAccessor] static System.Boolean get_MonitoringIsEnabled()
  - [PropertyAccessor] static System.Void set_MonitoringIsEnabled(System.Boolean value)
  - [PropertyAccessor] System.Int64 get_MonitoringSurvivedMemorySize()
  - [PropertyAccessor] static System.Int64 get_MonitoringSurvivedProcessMemorySize()
  - [PropertyAccessor] System.Int64 get_MonitoringTotalAllocatedMemorySize()
  - [PropertyAccessor] System.TimeSpan get_MonitoringTotalProcessorTime()
  - [PropertyAccessor] System.String get_RelativeSearchPath()
  - [PropertyAccessor] System.Boolean get_ShadowCopyFiles()
  - [EventAccessor] System.Void add_AssemblyLoad(System.AssemblyLoadEventHandler value)
  - [EventAccessor] System.Void remove_AssemblyLoad(System.AssemblyLoadEventHandler value)
  - [EventAccessor] System.Void add_FirstChanceException(System.EventHandler`1<System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs> value)
  - [EventAccessor] System.Void remove_FirstChanceException(System.EventHandler`1<System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs> value)
  - [EventAccessor] System.Void add_ProcessExit(System.EventHandler value)
  - [EventAccessor] System.Void remove_ProcessExit(System.EventHandler value)
  - [EventAccessor] System.Void add_ReflectionOnlyAssemblyResolve(System.ResolveEventHandler value)
  - [EventAccessor] System.Void remove_ReflectionOnlyAssemblyResolve(System.ResolveEventHandler value)
  - [EventAccessor] System.Void add_ResourceResolve(System.ResolveEventHandler value)
  - [EventAccessor] System.Void remove_ResourceResolve(System.ResolveEventHandler value)
  - [EventAccessor] System.Void add_TypeResolve(System.ResolveEventHandler value)
  - [EventAccessor] System.Void remove_TypeResolve(System.ResolveEventHandler value)
  - [Method] System.Void AppendPrivatePath(System.String path)
  - [Method] System.String ApplyPolicy(System.String assemblyName)
  - [Method] System.Void ClearPrivatePath()
  - [Method] System.Void ClearShadowCopyPath()
  - [Method] static System.AppDomain CreateDomain(System.String friendlyName)
  - [Method] System.Int32 ExecuteAssembly(System.String assemblyFile)
  - [Method] System.Int32 ExecuteAssembly(System.String assemblyFile, System.String[] args)
  - [Method] System.Int32 ExecuteAssembly(System.String assemblyFile, System.String[] args, System.Byte[] hashValue, System.Configuration.Assemblies.AssemblyHashAlgorithm hashAlgorithm)
  - [Method] System.Int32 ExecuteAssemblyByName(System.Reflection.AssemblyName assemblyName, System.String[] args)
  - [Method] System.Int32 ExecuteAssemblyByName(System.String assemblyName)
  - [Method] System.Int32 ExecuteAssemblyByName(System.String assemblyName, System.String[] args)
  - [Method] static System.Int32 GetCurrentThreadId()
  - [Method] System.Nullable`1<System.Boolean> IsCompatibilitySwitchSet(System.String value)
  - [Method] System.Boolean IsDefaultAppDomain()
  - [Method] System.Reflection.Assembly Load(System.Byte[] rawAssembly, System.Byte[] rawSymbolStore)
  - [Method] System.Reflection.Assembly[] ReflectionOnlyGetAssemblies()
  - [Method] System.Void SetCachePath(System.String path)
  - [Method] System.Void SetData(System.String name, System.Object data)
  - [Method] System.Void SetDynamicBase(System.String path)
  - [Method] System.Void SetPrincipalPolicy(System.Security.Principal.PrincipalPolicy policy)
  - [Method] System.Void SetShadowCopyFiles()
  - [Method] System.Void SetShadowCopyPath(System.String path)
  - [Method] System.Void SetThreadPrincipal(System.Security.Principal.IPrincipal principal)
  - [Method] static System.Void Unload(System.AppDomain domain)

class System.AppDomainUnloadedException  [mscorlib.dll | kept 2/4, stripped 2]
  - [Ctor] .ctor(System.String message)
  - [Ctor] .ctor(System.String message, System.Exception innerException)

struct System.ArraySegment`1  [mscorlib.dll | kept 8/10, stripped 2]
  - [Method] static System.Boolean op_Equality(System.ArraySegment`1<!0> a, System.ArraySegment`1<!0> b)
  - [Method] static System.Boolean op_Inequality(System.ArraySegment`1<!0> a, System.ArraySegment`1<!0> b)

class System.ArrayTypeMismatchException  [mscorlib.dll | kept 2/4, stripped 2]
  - [Ctor] .ctor(System.String message)
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.AssemblyLoadEventArgs  [mscorlib.dll | kept 1/2, stripped 1]
  - [PropertyAccessor] System.Reflection.Assembly get_LoadedAssembly()

delegate System.AssemblyLoadEventHandler  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object sender, System.AssemblyLoadEventArgs args, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.BadImageFormatException  [mscorlib.dll | kept 8/11, stripped 3]
  - [Ctor] .ctor(System.String message, System.String fileName, System.Exception inner)
  - [PropertyAccessor] System.String get_FileName()
  - [PropertyAccessor] System.String get_FusionLog()

class System.CLSCompliantAttribute  [mscorlib.dll | kept 1/2, stripped 1]
  - [PropertyAccessor] System.Boolean get_IsCompliant()

class System.CannotUnloadAppDomainException  [mscorlib.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.Console  [mscorlib.dll | kept 11/103, stripped 92]
  - [PropertyAccessor] static System.ConsoleColor get_BackgroundColor()
  - [PropertyAccessor] static System.Void set_BackgroundColor(System.ConsoleColor value)
  - [PropertyAccessor] static System.Int32 get_BufferHeight()
  - [PropertyAccessor] static System.Void set_BufferHeight(System.Int32 value)
  - [PropertyAccessor] static System.Int32 get_BufferWidth()
  - [PropertyAccessor] static System.Void set_BufferWidth(System.Int32 value)
  - [PropertyAccessor] static System.Boolean get_CapsLock()
  - [PropertyAccessor] static System.Int32 get_CursorLeft()
  - [PropertyAccessor] static System.Void set_CursorLeft(System.Int32 value)
  - [PropertyAccessor] static System.Int32 get_CursorSize()
  - [PropertyAccessor] static System.Void set_CursorSize(System.Int32 value)
  - [PropertyAccessor] static System.Int32 get_CursorTop()
  - [PropertyAccessor] static System.Void set_CursorTop(System.Int32 value)
  - [PropertyAccessor] static System.Boolean get_CursorVisible()
  - [PropertyAccessor] static System.Void set_CursorVisible(System.Boolean value)
  - [PropertyAccessor] static System.ConsoleColor get_ForegroundColor()
  - [PropertyAccessor] static System.Void set_ForegroundColor(System.ConsoleColor value)
  - [PropertyAccessor] static System.IO.TextReader get_In()
  - [PropertyAccessor] static System.Void set_InputEncoding(System.Text.Encoding value)
  - [PropertyAccessor] static System.Boolean get_IsErrorRedirected()
  - [PropertyAccessor] static System.Boolean get_IsInputRedirected()
  - [PropertyAccessor] static System.Boolean get_IsOutputRedirected()
  - [PropertyAccessor] static System.Boolean get_KeyAvailable()
  - [PropertyAccessor] static System.Int32 get_LargestWindowHeight()
  - [PropertyAccessor] static System.Int32 get_LargestWindowWidth()
  - [PropertyAccessor] static System.Boolean get_NumberLock()
  - [PropertyAccessor] static System.IO.TextWriter get_Out()
  - [PropertyAccessor] static System.Void set_OutputEncoding(System.Text.Encoding value)
  - [PropertyAccessor] static System.String get_Title()
  - [PropertyAccessor] static System.Void set_Title(System.String value)
  - [PropertyAccessor] static System.Boolean get_TreatControlCAsInput()
  - [PropertyAccessor] static System.Void set_TreatControlCAsInput(System.Boolean value)
  - [PropertyAccessor] static System.Int32 get_WindowHeight()
  - [PropertyAccessor] static System.Void set_WindowHeight(System.Int32 value)
  - [PropertyAccessor] static System.Int32 get_WindowLeft()
  - [PropertyAccessor] static System.Void set_WindowLeft(System.Int32 value)
  - [PropertyAccessor] static System.Int32 get_WindowTop()
  - [PropertyAccessor] static System.Void set_WindowTop(System.Int32 value)
  - [PropertyAccessor] static System.Int32 get_WindowWidth()
  - [PropertyAccessor] static System.Void set_WindowWidth(System.Int32 value)
  - [EventAccessor] static System.Void add_CancelKeyPress(System.ConsoleCancelEventHandler value)
  - [EventAccessor] static System.Void remove_CancelKeyPress(System.ConsoleCancelEventHandler value)
  - [Method] static System.Void Beep()
  - [Method] static System.Void Beep(System.Int32 frequency, System.Int32 duration)
  - [Method] static System.Void Clear()
  - [Method] static System.Void MoveBufferArea(System.Int32 sourceLeft, System.Int32 sourceTop, System.Int32 sourceWidth, System.Int32 sourceHeight, System.Int32 targetLeft, System.Int32 targetTop)
  - [Method] static System.Void MoveBufferArea(System.Int32 sourceLeft, System.Int32 sourceTop, System.Int32 sourceWidth, System.Int32 sourceHeight, System.Int32 targetLeft, System.Int32 targetTop, System.Char sourceChar, System.ConsoleColor sourceForeColor, System.ConsoleColor sourceBackColor)
  - [Method] static System.IO.Stream OpenStandardError()
  - [Method] static System.IO.Stream OpenStandardInput()
  - [Method] static System.IO.Stream OpenStandardOutput()
  - [Method] static System.Int32 Read()
  - [Method] static System.String ReadLine()
  - [Method] static System.Void ResetColor()
  - [Method] static System.Void SetBufferSize(System.Int32 width, System.Int32 height)
  - [Method] static System.Void SetCursorPosition(System.Int32 left, System.Int32 top)
  - [Method] static System.Void SetIn(System.IO.TextReader newIn)
  - [Method] static System.Void SetWindowPosition(System.Int32 left, System.Int32 top)
  - [Method] static System.Void SetWindowSize(System.Int32 width, System.Int32 height)
  - [Method] static System.Void Write(System.Boolean value)
  - [Method] static System.Void Write(System.Char value)
  - [Method] static System.Void Write(System.Char[] buffer)
  - [Method] static System.Void Write(System.Char[] buffer, System.Int32 index, System.Int32 count)
  - [Method] static System.Void Write(System.Decimal value)
  - [Method] static System.Void Write(System.Double value)
  - [Method] static System.Void Write(System.Int32 value)
  - [Method] static System.Void Write(System.Int64 value)
  - [Method] static System.Void Write(System.Object value)
  - [Method] static System.Void Write(System.Single value)
  - [Method] static System.Void Write(System.String value)
  - [Method] static System.Void Write(System.String format, System.Object arg0)
  - [Method] static System.Void Write(System.String format, System.Object arg0, System.Object arg1)
  - [Method] static System.Void Write(System.String format, System.Object arg0, System.Object arg1, System.Object arg2)
  - [Method] static System.Void Write(System.String format, System.Object[] arg)
  - [Method] static System.Void Write(System.UInt32 value)
  - [Method] static System.Void Write(System.UInt64 value)
  - [Method] static System.Void WriteLine()
  - [Method] static System.Void WriteLine(System.Boolean value)
  - [Method] static System.Void WriteLine(System.Char value)
  - [Method] static System.Void WriteLine(System.Char[] buffer)
  - [Method] static System.Void WriteLine(System.Char[] buffer, System.Int32 index, System.Int32 count)
  - [Method] static System.Void WriteLine(System.Decimal value)
  - [Method] static System.Void WriteLine(System.Double value)
  - [Method] static System.Void WriteLine(System.Int32 value)
  - [Method] static System.Void WriteLine(System.Int64 value)
  - [Method] static System.Void WriteLine(System.Object value)
  - [Method] static System.Void WriteLine(System.Single value)
  - [Method] static System.Void WriteLine(System.String value)
  - [Method] static System.Void WriteLine(System.String format, System.Object arg0, System.Object arg1)
  - [Method] static System.Void WriteLine(System.String format, System.Object arg0, System.Object arg1, System.Object arg2)
  - [Method] static System.Void WriteLine(System.String format, System.Object[] arg)
  - [Method] static System.Void WriteLine(System.UInt32 value)
  - [Method] static System.Void WriteLine(System.UInt64 value)

class System.ConsoleCancelEventArgs  [mscorlib.dll | kept 1/3, stripped 2]
  - [PropertyAccessor] System.Void set_Cancel(System.Boolean value)
  - [PropertyAccessor] System.ConsoleSpecialKey get_SpecialKey()

delegate System.ConsoleCancelEventHandler  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object sender, System.ConsoleCancelEventArgs e, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

struct System.ConsoleKeyInfo  [mscorlib.dll | kept 6/9, stripped 3]
  - [PropertyAccessor] System.ConsoleModifiers get_Modifiers()
  - [Method] static System.Boolean op_Equality(System.ConsoleKeyInfo a, System.ConsoleKeyInfo b)
  - [Method] static System.Boolean op_Inequality(System.ConsoleKeyInfo a, System.ConsoleKeyInfo b)

class System.ContextMarshalException  [mscorlib.dll | kept 2/4, stripped 2]
  - [Ctor] .ctor(System.String message)
  - [Ctor] .ctor(System.String message, System.Exception inner)

struct System.DateTimeOffset  [mscorlib.dll | kept 40/78, stripped 38]
  - [PropertyAccessor] System.DateTime get_Date()
  - [PropertyAccessor] System.DayOfWeek get_DayOfWeek()
  - [PropertyAccessor] System.Int32 get_DayOfYear()
  - [PropertyAccessor] System.Int64 get_UtcTicks()
  - [Method] System.DateTimeOffset Add(System.TimeSpan timeSpan)
  - [Method] System.DateTimeOffset AddDays(System.Double days)
  - [Method] System.DateTimeOffset AddHours(System.Double hours)
  - [Method] System.DateTimeOffset AddMilliseconds(System.Double milliseconds)
  - [Method] System.DateTimeOffset AddMinutes(System.Double minutes)
  - [Method] System.DateTimeOffset AddMonths(System.Int32 months)
  - [Method] System.DateTimeOffset AddSeconds(System.Double seconds)
  - [Method] System.DateTimeOffset AddTicks(System.Int64 ticks)
  - [Method] System.DateTimeOffset AddYears(System.Int32 years)
  - [Method] static System.Boolean Equals(System.DateTimeOffset first, System.DateTimeOffset second)
  - [Method] System.Boolean EqualsExact(System.DateTimeOffset other)
  - [Method] static System.DateTimeOffset FromUnixTimeMilliseconds(System.Int64 milliseconds)
  - [Method] static System.DateTimeOffset FromUnixTimeSeconds(System.Int64 seconds)
  - [Method] static System.DateTimeOffset op_Addition(System.DateTimeOffset dateTimeOffset, System.TimeSpan timeSpan)
  - [Method] static System.Boolean op_GreaterThan(System.DateTimeOffset left, System.DateTimeOffset right)
  - [Method] static System.Boolean op_GreaterThanOrEqual(System.DateTimeOffset left, System.DateTimeOffset right)
  - [Method] static System.Boolean op_LessThan(System.DateTimeOffset left, System.DateTimeOffset right)
  - [Method] static System.Boolean op_LessThanOrEqual(System.DateTimeOffset left, System.DateTimeOffset right)
  - [Method] static System.TimeSpan op_Subtraction(System.DateTimeOffset left, System.DateTimeOffset right)
  - [Method] static System.DateTimeOffset op_Subtraction(System.DateTimeOffset dateTimeOffset, System.TimeSpan timeSpan)
  - [Method] static System.DateTimeOffset Parse(System.String input)
  - [Method] static System.DateTimeOffset ParseExact(System.String input, System.String format, System.IFormatProvider formatProvider)
  - [Method] static System.DateTimeOffset ParseExact(System.String input, System.String format, System.IFormatProvider formatProvider, System.Globalization.DateTimeStyles styles)
  - [Method] static System.DateTimeOffset ParseExact(System.String input, System.String[] formats, System.IFormatProvider formatProvider, System.Globalization.DateTimeStyles styles)
  - [Method] System.TimeSpan Subtract(System.DateTimeOffset value)
  - [Method] System.DateTimeOffset Subtract(System.TimeSpan value)
  - [Method] System.DateTimeOffset ToLocalTime()
  - [Method] System.DateTimeOffset ToOffset(System.TimeSpan offset)
  - [Method] System.String ToString(System.String format)
  - [Method] System.DateTimeOffset ToUniversalTime()
  - [Method] System.Int64 ToUnixTimeMilliseconds()
  - [Method] System.Int64 ToUnixTimeSeconds()
  - [Method] static System.Boolean TryParse(System.String input, System.DateTimeOffset& result)
  - [Method] static System.Boolean TryParseExact(System.String input, System.String[] formats, System.IFormatProvider formatProvider, System.Globalization.DateTimeStyles styles, System.DateTimeOffset& result)

struct System.Decimal  [mscorlib.dll | kept 74/94, stripped 20]
  - [Method] static System.Boolean Equals(System.Decimal d1, System.Decimal d2)
  - [Method] static System.Decimal FromOACurrency(System.Int64 cy)
  - [Method] static System.Decimal op_Decrement(System.Decimal d)
  - [Method] static System.Byte op_Explicit(System.Decimal value)
  - [Method] static System.Char op_Explicit(System.Decimal value)
  - [Method] static System.Int16 op_Explicit(System.Decimal value)
  - [Method] static System.SByte op_Explicit(System.Decimal value)
  - [Method] static System.UInt16 op_Explicit(System.Decimal value)
  - [Method] static System.UInt32 op_Explicit(System.Decimal value)
  - [Method] static System.Decimal op_Modulus(System.Decimal d1, System.Decimal d2)
  - [Method] static System.Decimal op_UnaryPlus(System.Decimal d)
  - [Method] static System.Decimal Parse(System.String s)
  - [Method] static System.Decimal Parse(System.String s, System.Globalization.NumberStyles style)
  - [Method] static System.Decimal Remainder(System.Decimal d1, System.Decimal d2)
  - [Method] static System.Decimal Round(System.Decimal d)
  - [Method] static System.Decimal Round(System.Decimal d, System.MidpointRounding mode)
  - [Method] static System.Decimal Subtract(System.Decimal d1, System.Decimal d2)
  - [Method] static System.Int64 ToOACurrency(System.Decimal value)
  - [Method] System.String ToString(System.String format)
  - [Method] static System.Boolean TryParse(System.String s, System.Decimal& result)

class System.DivideByZeroException  [mscorlib.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.DllNotFoundException  [mscorlib.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception inner)

class System.DuplicateWaitObjectException  [mscorlib.dll | kept 2/5, stripped 3]
  - [Ctor] .ctor(System.String parameterName)
  - [Ctor] .ctor(System.String message, System.Exception innerException)
  - [Ctor] .ctor(System.String parameterName, System.String message)

class System.EntryPointNotFoundException  [mscorlib.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception inner)

delegate System.EventHandler  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object sender, System.EventArgs e, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

delegate System.EventHandler`1  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object sender, !0 e, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.ExecutionEngineException  [mscorlib.dll | kept 2/3, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.FieldAccessException  [mscorlib.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception inner)

class System.FormattableString  [mscorlib.dll | kept 7/8, stripped 1]
  - [Method] static System.String Invariant(System.FormattableString formattable)

delegate System.Func`10  [System.Core.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 arg1, !1 arg2, !2 arg3, !3 arg4, !4 arg5, !5 arg6, !6 arg7, !7 arg8, !8 arg9, System.AsyncCallback callback, System.Object object)
  - [Method] !9 EndInvoke(System.IAsyncResult result)

delegate System.Func`11  [System.Core.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 arg1, !1 arg2, !2 arg3, !3 arg4, !4 arg5, !5 arg6, !6 arg7, !7 arg8, !8 arg9, !9 arg10, System.AsyncCallback callback, System.Object object)
  - [Method] !10 EndInvoke(System.IAsyncResult result)

delegate System.Func`12  [System.Core.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 arg1, !1 arg2, !2 arg3, !3 arg4, !4 arg5, !5 arg6, !6 arg7, !7 arg8, !8 arg9, !9 arg10, !10 arg11, System.AsyncCallback callback, System.Object object)
  - [Method] !11 EndInvoke(System.IAsyncResult result)

delegate System.Func`13  [System.Core.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 arg1, !1 arg2, !2 arg3, !3 arg4, !4 arg5, !5 arg6, !6 arg7, !7 arg8, !8 arg9, !9 arg10, !10 arg11, !11 arg12, System.AsyncCallback callback, System.Object object)
  - [Method] !12 EndInvoke(System.IAsyncResult result)

delegate System.Func`14  [System.Core.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 arg1, !1 arg2, !2 arg3, !3 arg4, !4 arg5, !5 arg6, !6 arg7, !7 arg8, !8 arg9, !9 arg10, !10 arg11, !11 arg12, !12 arg13, System.AsyncCallback callback, System.Object object)
  - [Method] !13 EndInvoke(System.IAsyncResult result)

delegate System.Func`15  [System.Core.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 arg1, !1 arg2, !2 arg3, !3 arg4, !4 arg5, !5 arg6, !6 arg7, !7 arg8, !8 arg9, !9 arg10, !10 arg11, !11 arg12, !12 arg13, !13 arg14, System.AsyncCallback callback, System.Object object)
  - [Method] !14 EndInvoke(System.IAsyncResult result)

delegate System.Func`16  [System.Core.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 arg1, !1 arg2, !2 arg3, !3 arg4, !4 arg5, !5 arg6, !6 arg7, !7 arg8, !8 arg9, !9 arg10, !10 arg11, !11 arg12, !12 arg13, !13 arg14, !14 arg15, System.AsyncCallback callback, System.Object object)
  - [Method] !15 EndInvoke(System.IAsyncResult result)

delegate System.Func`17  [System.Core.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 arg1, !1 arg2, !2 arg3, !3 arg4, !4 arg5, !5 arg6, !6 arg7, !7 arg8, !8 arg9, !9 arg10, !10 arg11, !11 arg12, !12 arg13, !13 arg14, !14 arg15, !15 arg16, System.AsyncCallback callback, System.Object object)
  - [Method] !16 EndInvoke(System.IAsyncResult result)

delegate System.Func`4  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 arg1, !1 arg2, !2 arg3, System.AsyncCallback callback, System.Object object)
  - [Method] !3 EndInvoke(System.IAsyncResult result)

delegate System.Func`5  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 arg1, !1 arg2, !2 arg3, !3 arg4, System.AsyncCallback callback, System.Object object)
  - [Method] !4 EndInvoke(System.IAsyncResult result)

delegate System.Func`6  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 arg1, !1 arg2, !2 arg3, !3 arg4, !4 arg5, System.AsyncCallback callback, System.Object object)
  - [Method] !5 EndInvoke(System.IAsyncResult result)

delegate System.Func`7  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 arg1, !1 arg2, !2 arg3, !3 arg4, !4 arg5, !5 arg6, System.AsyncCallback callback, System.Object object)
  - [Method] !6 EndInvoke(System.IAsyncResult result)

delegate System.Func`8  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 arg1, !1 arg2, !2 arg3, !3 arg4, !4 arg5, !5 arg6, !6 arg7, System.AsyncCallback callback, System.Object object)
  - [Method] !7 EndInvoke(System.IAsyncResult result)

delegate System.Func`9  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 arg1, !1 arg2, !2 arg3, !3 arg4, !4 arg5, !5 arg6, !6 arg7, !7 arg8, System.AsyncCallback callback, System.Object object)
  - [Method] !8 EndInvoke(System.IAsyncResult result)

struct System.Guid  [mscorlib.dll | kept 20/22, stripped 2]
  - [Ctor] .ctor(System.UInt32 a, System.UInt16 b, System.UInt16 c, System.Byte d, System.Byte e, System.Byte f, System.Byte g, System.Byte h, System.Byte i, System.Byte j, System.Byte k)
  - [Method] static System.Guid ParseExact(System.String input, System.String format)

class System.InsufficientExecutionStackException  [mscorlib.dll | kept 1/3, stripped 2]
  - [Ctor] .ctor(System.String message)
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.InvalidCastException  [mscorlib.dll | kept 3/5, stripped 2]
  - [Ctor] .ctor(System.String message, System.Exception innerException)
  - [Ctor] .ctor(System.String message, System.Int32 errorCode)

class System.InvalidProgramException  [mscorlib.dll | kept 2/3, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception inner)

class System.InvalidTimeZoneException  [mscorlib.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.Lazy`1  [mscorlib.dll | kept 6/9, stripped 3]
  - [Ctor] .ctor(System.Boolean isThreadSafe)
  - [Ctor] .ctor(System.Func`1<!0> valueFactory, System.Boolean isThreadSafe)
  - [Ctor] .ctor(System.Threading.LazyThreadSafetyMode mode)

class System.MarshalByRefObject  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.Object GetLifetimeService()
  - [Method] System.MarshalByRefObject MemberwiseClone(System.Boolean cloneIdentity)

class System.MemberAccessException  [mscorlib.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception inner)

class System.MethodAccessException  [mscorlib.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception inner)

class System.MissingFieldException  [mscorlib.dll | kept 5/6, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception inner)

class System.MissingMemberException  [mscorlib.dll | kept 8/10, stripped 2]
  - [Ctor] .ctor(System.String message, System.Exception inner)
  - [Ctor] .ctor(System.String className, System.String memberName)

class System.MissingMethodException  [mscorlib.dll | kept 5/6, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception inner)

struct System.ModuleHandle  [mscorlib.dll | kept 4/16, stripped 12]
  - [PropertyAccessor] System.Int32 get_MDStreamVersion()
  - [Method] System.Boolean Equals(System.ModuleHandle handle)
  - [Method] System.RuntimeFieldHandle GetRuntimeFieldHandleFromMetadataToken(System.Int32 fieldToken)
  - [Method] System.RuntimeMethodHandle GetRuntimeMethodHandleFromMetadataToken(System.Int32 methodToken)
  - [Method] System.RuntimeTypeHandle GetRuntimeTypeHandleFromMetadataToken(System.Int32 typeToken)
  - [Method] static System.Boolean op_Inequality(System.ModuleHandle left, System.ModuleHandle right)
  - [Method] System.RuntimeFieldHandle ResolveFieldHandle(System.Int32 fieldToken)
  - [Method] System.RuntimeFieldHandle ResolveFieldHandle(System.Int32 fieldToken, System.RuntimeTypeHandle[] typeInstantiationContext, System.RuntimeTypeHandle[] methodInstantiationContext)
  - [Method] System.RuntimeMethodHandle ResolveMethodHandle(System.Int32 methodToken)
  - [Method] System.RuntimeMethodHandle ResolveMethodHandle(System.Int32 methodToken, System.RuntimeTypeHandle[] typeInstantiationContext, System.RuntimeTypeHandle[] methodInstantiationContext)
  - [Method] System.RuntimeTypeHandle ResolveTypeHandle(System.Int32 typeToken)
  - [Method] System.RuntimeTypeHandle ResolveTypeHandle(System.Int32 typeToken, System.RuntimeTypeHandle[] typeInstantiationContext, System.RuntimeTypeHandle[] methodInstantiationContext)

class System.MulticastNotSupportedException  [mscorlib.dll | kept 2/3, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception inner)

class System.NotFiniteNumberException  [mscorlib.dll | kept 3/9, stripped 6]
  - [Ctor] .ctor(System.Double offendingNumber)
  - [Ctor] .ctor(System.String message)
  - [Ctor] .ctor(System.String message, System.Double offendingNumber)
  - [Ctor] .ctor(System.String message, System.Double offendingNumber, System.Exception innerException)
  - [Ctor] .ctor(System.String message, System.Exception innerException)
  - [PropertyAccessor] System.Double get_OffendingNumber()

class System.NotImplementedException  [mscorlib.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception inner)

class System.NullReferenceException  [mscorlib.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.Nullable  [mscorlib.dll | kept 1/3, stripped 2]
  - [Method] static System.Int32 Compare<T>(System.Nullable`1<!!0> n1, System.Nullable`1<!!0> n2)
  - [Method] static System.Boolean Equals<T>(System.Nullable`1<!!0> n1, System.Nullable`1<!!0> n2)

class System.OperatingSystem  [mscorlib.dll | kept 7/8, stripped 1]
  - [PropertyAccessor] System.String get_ServicePack()

class System.OutOfMemoryException  [mscorlib.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.PlatformNotSupportedException  [mscorlib.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception inner)

class System.RankException  [mscorlib.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.ResolveEventArgs  [mscorlib.dll | kept 3/4, stripped 1]
  - [PropertyAccessor] System.Reflection.Assembly get_RequestingAssembly()

delegate System.ResolveEventHandler  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object sender, System.ResolveEventArgs args, System.AsyncCallback callback, System.Object object)
  - [Method] System.Reflection.Assembly EndInvoke(System.IAsyncResult result)

struct System.RuntimeMethodHandle  [mscorlib.dll | kept 4/8, stripped 4]
  - [Method] System.Boolean Equals(System.RuntimeMethodHandle handle)
  - [Method] System.IntPtr GetFunctionPointer()
  - [Method] static System.Boolean op_Equality(System.RuntimeMethodHandle left, System.RuntimeMethodHandle right)
  - [Method] static System.Boolean op_Inequality(System.RuntimeMethodHandle left, System.RuntimeMethodHandle right)

struct System.SByte  [mscorlib.dll | kept 14/18, stripped 4]
  - [Method] static System.SByte Parse(System.String s)
  - [Method] static System.SByte Parse(System.String s, System.Globalization.NumberStyles style)
  - [Method] System.String ToString(System.String format)
  - [Method] static System.Boolean TryParse(System.String s, System.SByte& result)

class System.StackOverflowException  [mscorlib.dll | kept 2/3, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.TimeZone  [mscorlib.dll | kept 1/10, stripped 9]
  - [PropertyAccessor] static System.TimeZone get_CurrentTimeZone()
  - [PropertyAccessor] System.String get_DaylightName()
  - [PropertyAccessor] System.String get_StandardName()
  - [Method] System.Globalization.DaylightTime GetDaylightChanges(System.Int32 year)
  - [Method] System.TimeSpan GetUtcOffset(System.DateTime time)
  - [Method] System.Boolean IsDaylightSavingTime(System.DateTime time)
  - [Method] static System.Boolean IsDaylightSavingTime(System.DateTime time, System.Globalization.DaylightTime daylightTimes)
  - [Method] System.DateTime ToLocalTime(System.DateTime time)
  - [Method] System.DateTime ToUniversalTime(System.DateTime time)

class System.TimeZoneInfo  [mscorlib.dll | kept 14/40, stripped 26]
  - [PropertyAccessor] System.String get_DaylightName()
  - [PropertyAccessor] System.String get_StandardName()
  - [PropertyAccessor] System.Boolean get_SupportsDaylightSavingTime()
  - [Method] static System.DateTime ConvertTime(System.DateTime dateTime, System.TimeZoneInfo destinationTimeZone)
  - [Method] static System.DateTime ConvertTime(System.DateTime dateTime, System.TimeZoneInfo sourceTimeZone, System.TimeZoneInfo destinationTimeZone)
  - [Method] static System.DateTimeOffset ConvertTime(System.DateTimeOffset dateTimeOffset, System.TimeZoneInfo destinationTimeZone)
  - [Method] static System.DateTime ConvertTimeBySystemTimeZoneId(System.DateTime dateTime, System.String destinationTimeZoneId)
  - [Method] static System.DateTime ConvertTimeBySystemTimeZoneId(System.DateTime dateTime, System.String sourceTimeZoneId, System.String destinationTimeZoneId)
  - [Method] static System.DateTimeOffset ConvertTimeBySystemTimeZoneId(System.DateTimeOffset dateTimeOffset, System.String destinationTimeZoneId)
  - [Method] static System.DateTime ConvertTimeFromUtc(System.DateTime dateTime, System.TimeZoneInfo destinationTimeZone)
  - [Method] static System.DateTime ConvertTimeToUtc(System.DateTime dateTime)
  - [Method] static System.DateTime ConvertTimeToUtc(System.DateTime dateTime, System.TimeZoneInfo sourceTimeZone)
  - [Method] static System.TimeZoneInfo CreateCustomTimeZone(System.String id, System.TimeSpan baseUtcOffset, System.String displayName, System.String standardDisplayName, System.String daylightDisplayName, System.TimeZoneInfo+AdjustmentRule[] adjustmentRules)
  - [Method] static System.TimeZoneInfo CreateCustomTimeZone(System.String id, System.TimeSpan baseUtcOffset, System.String displayName, System.String standardDisplayName, System.String daylightDisplayName, System.TimeZoneInfo+AdjustmentRule[] adjustmentRules, System.Boolean disableDaylightSavingTime)
  - [Method] static System.TimeZoneInfo FindSystemTimeZoneById(System.String id)
  - [Method] static System.TimeZoneInfo FromSerializedString(System.String source)
  - [Method] System.TimeZoneInfo+AdjustmentRule[] GetAdjustmentRules()
  - [Method] System.TimeSpan[] GetAmbiguousTimeOffsets(System.DateTime dateTime)
  - [Method] System.TimeSpan[] GetAmbiguousTimeOffsets(System.DateTimeOffset dateTimeOffset)
  - [Method] System.TimeSpan GetUtcOffset(System.DateTimeOffset dateTimeOffset)
  - [Method] System.Boolean IsAmbiguousTime(System.DateTime dateTime)
  - [Method] System.Boolean IsAmbiguousTime(System.DateTimeOffset dateTimeOffset)
  - [Method] System.Boolean IsDaylightSavingTime(System.DateTime dateTime)
  - [Method] System.Boolean IsDaylightSavingTime(System.DateTimeOffset dateTimeOffset)
  - [Method] System.Boolean IsInvalidTime(System.DateTime dateTime)
  - [Method] System.String ToSerializedString()

class System.TimeZoneInfo+AdjustmentRule  [mscorlib.dll | kept 7/8, stripped 1]
  - [Method] static System.TimeZoneInfo+AdjustmentRule CreateAdjustmentRule(System.DateTime dateStart, System.DateTime dateEnd, System.TimeSpan daylightDelta, System.TimeZoneInfo+TransitionTime daylightTransitionStart, System.TimeZoneInfo+TransitionTime daylightTransitionEnd)

struct System.TimeZoneInfo+TransitionTime  [mscorlib.dll | kept 12/13, stripped 1]
  - [Method] static System.Boolean op_Equality(System.TimeZoneInfo+TransitionTime t1, System.TimeZoneInfo+TransitionTime t2)

class System.TimeZoneNotFoundException  [mscorlib.dll | kept 2/4, stripped 2]
  - [Ctor] .ctor(System.String message)
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.TimeoutException  [mscorlib.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.Tuple  [mscorlib.dll | kept 2/8, stripped 6]
  - [Method] static System.Tuple`1<!!0> Create<T1>(!!0 item1)
  - [Method] static System.Tuple`4<!!0,!!1,!!2,!!3> Create<T1, T2, T3, T4>(!!0 item1, !!1 item2, !!2 item3, !!3 item4)
  - [Method] static System.Tuple`5<!!0,!!1,!!2,!!3,!!4> Create<T1, T2, T3, T4, T5>(!!0 item1, !!1 item2, !!2 item3, !!3 item4, !!4 item5)
  - [Method] static System.Tuple`6<!!0,!!1,!!2,!!3,!!4,!!5> Create<T1, T2, T3, T4, T5, T6>(!!0 item1, !!1 item2, !!2 item3, !!3 item4, !!4 item5, !!5 item6)
  - [Method] static System.Tuple`7<!!0,!!1,!!2,!!3,!!4,!!5,!!6> Create<T1, T2, T3, T4, T5, T6, T7>(!!0 item1, !!1 item2, !!2 item3, !!3 item4, !!4 item5, !!5 item6, !!6 item7)
  - [Method] static System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`1<!!7>> Create<T1, T2, T3, T4, T5, T6, T7, T8>(!!0 item1, !!1 item2, !!2 item3, !!3 item4, !!4 item5, !!5 item6, !!6 item7, !!7 item8)

class System.TupleExtensions  [mscorlib.dll | kept 1/63, stripped 62]
  - [Method] static System.Void Deconstruct<T1>(System.Tuple`1<!!0> value, !!0& item1)
  - [Method] static System.Void Deconstruct<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`3<!!7,!!8,!!9>> value, !!0& item1, !!1& item2, !!2& item3, !!3& item4, !!4& item5, !!5& item6, !!6& item7, !!7& item8, !!8& item9, !!9& item10)
  - [Method] static System.Void Deconstruct<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`4<!!7,!!8,!!9,!!10>> value, !!0& item1, !!1& item2, !!2& item3, !!3& item4, !!4& item5, !!5& item6, !!6& item7, !!7& item8, !!8& item9, !!9& item10, !!10& item11)
  - [Method] static System.Void Deconstruct<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`5<!!7,!!8,!!9,!!10,!!11>> value, !!0& item1, !!1& item2, !!2& item3, !!3& item4, !!4& item5, !!5& item6, !!6& item7, !!7& item8, !!8& item9, !!9& item10, !!10& item11, !!11& item12)
  - [Method] static System.Void Deconstruct<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`6<!!7,!!8,!!9,!!10,!!11,!!12>> value, !!0& item1, !!1& item2, !!2& item3, !!3& item4, !!4& item5, !!5& item6, !!6& item7, !!7& item8, !!8& item9, !!9& item10, !!10& item11, !!11& item12, !!12& item13)
  - [Method] static System.Void Deconstruct<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`7<!!7,!!8,!!9,!!10,!!11,!!12,!!13>> value, !!0& item1, !!1& item2, !!2& item3, !!3& item4, !!4& item5, !!5& item6, !!6& item7, !!7& item8, !!8& item9, !!9& item10, !!10& item11, !!11& item12, !!12& item13, !!13& item14)
  - [Method] static System.Void Deconstruct<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.Tuple`1<!!14>>> value, !!0& item1, !!1& item2, !!2& item3, !!3& item4, !!4& item5, !!5& item6, !!6& item7, !!7& item8, !!8& item9, !!9& item10, !!10& item11, !!11& item12, !!12& item13, !!13& item14, !!14& item15)
  - [Method] static System.Void Deconstruct<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15, T16>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.Tuple`2<!!14,!!15>>> value, !!0& item1, !!1& item2, !!2& item3, !!3& item4, !!4& item5, !!5& item6, !!6& item7, !!7& item8, !!8& item9, !!9& item10, !!10& item11, !!11& item12, !!12& item13, !!13& item14, !!14& item15, !!15& item16)
  - [Method] static System.Void Deconstruct<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15, T16, T17>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.Tuple`3<!!14,!!15,!!16>>> value, !!0& item1, !!1& item2, !!2& item3, !!3& item4, !!4& item5, !!5& item6, !!6& item7, !!7& item8, !!8& item9, !!9& item10, !!10& item11, !!11& item12, !!12& item13, !!13& item14, !!14& item15, !!15& item16, !!16& item17)
  - [Method] static System.Void Deconstruct<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15, T16, T17, T18>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.Tuple`4<!!14,!!15,!!16,!!17>>> value, !!0& item1, !!1& item2, !!2& item3, !!3& item4, !!4& item5, !!5& item6, !!6& item7, !!7& item8, !!8& item9, !!9& item10, !!10& item11, !!11& item12, !!12& item13, !!13& item14, !!14& item15, !!15& item16, !!16& item17, !!17& item18)
  - [Method] static System.Void Deconstruct<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15, T16, T17, T18, T19>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.Tuple`5<!!14,!!15,!!16,!!17,!!18>>> value, !!0& item1, !!1& item2, !!2& item3, !!3& item4, !!4& item5, !!5& item6, !!6& item7, !!7& item8, !!8& item9, !!9& item10, !!10& item11, !!11& item12, !!12& item13, !!13& item14, !!14& item15, !!15& item16, !!16& item17, !!17& item18, !!18& item19)
  - [Method] static System.Void Deconstruct<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15, T16, T17, T18, T19, T20>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.Tuple`6<!!14,!!15,!!16,!!17,!!18,!!19>>> value, !!0& item1, !!1& item2, !!2& item3, !!3& item4, !!4& item5, !!5& item6, !!6& item7, !!7& item8, !!8& item9, !!9& item10, !!10& item11, !!11& item12, !!12& item13, !!13& item14, !!14& item15, !!15& item16, !!16& item17, !!17& item18, !!18& item19, !!19& item20)
  - [Method] static System.Void Deconstruct<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15, T16, T17, T18, T19, T20, T21>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.Tuple`7<!!14,!!15,!!16,!!17,!!18,!!19,!!20>>> value, !!0& item1, !!1& item2, !!2& item3, !!3& item4, !!4& item5, !!5& item6, !!6& item7, !!7& item8, !!8& item9, !!9& item10, !!10& item11, !!11& item12, !!12& item13, !!13& item14, !!14& item15, !!15& item16, !!16& item17, !!17& item18, !!18& item19, !!19& item20, !!20& item21)
  - [Method] static System.Void Deconstruct<T1, T2, T3>(System.Tuple`3<!!0,!!1,!!2> value, !!0& item1, !!1& item2, !!2& item3)
  - [Method] static System.Void Deconstruct<T1, T2, T3, T4>(System.Tuple`4<!!0,!!1,!!2,!!3> value, !!0& item1, !!1& item2, !!2& item3, !!3& item4)
  - [Method] static System.Void Deconstruct<T1, T2, T3, T4, T5>(System.Tuple`5<!!0,!!1,!!2,!!3,!!4> value, !!0& item1, !!1& item2, !!2& item3, !!3& item4, !!4& item5)
  - [Method] static System.Void Deconstruct<T1, T2, T3, T4, T5, T6>(System.Tuple`6<!!0,!!1,!!2,!!3,!!4,!!5> value, !!0& item1, !!1& item2, !!2& item3, !!3& item4, !!4& item5, !!5& item6)
  - [Method] static System.Void Deconstruct<T1, T2, T3, T4, T5, T6, T7>(System.Tuple`7<!!0,!!1,!!2,!!3,!!4,!!5,!!6> value, !!0& item1, !!1& item2, !!2& item3, !!3& item4, !!4& item5, !!5& item6, !!6& item7)
  - [Method] static System.Void Deconstruct<T1, T2, T3, T4, T5, T6, T7, T8>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`1<!!7>> value, !!0& item1, !!1& item2, !!2& item3, !!3& item4, !!4& item5, !!5& item6, !!6& item7, !!7& item8)
  - [Method] static System.Void Deconstruct<T1, T2, T3, T4, T5, T6, T7, T8, T9>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`2<!!7,!!8>> value, !!0& item1, !!1& item2, !!2& item3, !!3& item4, !!4& item5, !!5& item6, !!6& item7, !!7& item8, !!8& item9)
  - [Method] static System.Tuple`1<!!0> ToTuple<T1>(System.ValueTuple`1<!!0> value)
  - [Method] static System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`3<!!7,!!8,!!9>> ToTuple<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10>(System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`3<!!7,!!8,!!9>> value)
  - [Method] static System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`4<!!7,!!8,!!9,!!10>> ToTuple<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11>(System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`4<!!7,!!8,!!9,!!10>> value)
  - [Method] static System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`5<!!7,!!8,!!9,!!10,!!11>> ToTuple<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12>(System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`5<!!7,!!8,!!9,!!10,!!11>> value)
  - [Method] static System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`6<!!7,!!8,!!9,!!10,!!11,!!12>> ToTuple<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13>(System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`6<!!7,!!8,!!9,!!10,!!11,!!12>> value)
  - [Method] static System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`7<!!7,!!8,!!9,!!10,!!11,!!12,!!13>> ToTuple<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14>(System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`7<!!7,!!8,!!9,!!10,!!11,!!12,!!13>> value)
  - [Method] static System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.Tuple`1<!!14>>> ToTuple<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15>(System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.ValueTuple`1<!!14>>> value)
  - [Method] static System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.Tuple`2<!!14,!!15>>> ToTuple<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15, T16>(System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.ValueTuple`2<!!14,!!15>>> value)
  - [Method] static System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.Tuple`3<!!14,!!15,!!16>>> ToTuple<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15, T16, T17>(System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.ValueTuple`3<!!14,!!15,!!16>>> value)
  - [Method] static System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.Tuple`4<!!14,!!15,!!16,!!17>>> ToTuple<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15, T16, T17, T18>(System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.ValueTuple`4<!!14,!!15,!!16,!!17>>> value)
  - [Method] static System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.Tuple`5<!!14,!!15,!!16,!!17,!!18>>> ToTuple<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15, T16, T17, T18, T19>(System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.ValueTuple`5<!!14,!!15,!!16,!!17,!!18>>> value)
  - [Method] static System.Tuple`2<!!0,!!1> ToTuple<T1, T2>(System.ValueTuple`2<!!0,!!1> value)
  - [Method] static System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.Tuple`6<!!14,!!15,!!16,!!17,!!18,!!19>>> ToTuple<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15, T16, T17, T18, T19, T20>(System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.ValueTuple`6<!!14,!!15,!!16,!!17,!!18,!!19>>> value)
  - [Method] static System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.Tuple`7<!!14,!!15,!!16,!!17,!!18,!!19,!!20>>> ToTuple<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15, T16, T17, T18, T19, T20, T21>(System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.ValueTuple`7<!!14,!!15,!!16,!!17,!!18,!!19,!!20>>> value)
  - [Method] static System.Tuple`3<!!0,!!1,!!2> ToTuple<T1, T2, T3>(System.ValueTuple`3<!!0,!!1,!!2> value)
  - [Method] static System.Tuple`4<!!0,!!1,!!2,!!3> ToTuple<T1, T2, T3, T4>(System.ValueTuple`4<!!0,!!1,!!2,!!3> value)
  - [Method] static System.Tuple`5<!!0,!!1,!!2,!!3,!!4> ToTuple<T1, T2, T3, T4, T5>(System.ValueTuple`5<!!0,!!1,!!2,!!3,!!4> value)
  - [Method] static System.Tuple`6<!!0,!!1,!!2,!!3,!!4,!!5> ToTuple<T1, T2, T3, T4, T5, T6>(System.ValueTuple`6<!!0,!!1,!!2,!!3,!!4,!!5> value)
  - [Method] static System.Tuple`7<!!0,!!1,!!2,!!3,!!4,!!5,!!6> ToTuple<T1, T2, T3, T4, T5, T6, T7>(System.ValueTuple`7<!!0,!!1,!!2,!!3,!!4,!!5,!!6> value)
  - [Method] static System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`1<!!7>> ToTuple<T1, T2, T3, T4, T5, T6, T7, T8>(System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`1<!!7>> value)
  - [Method] static System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`2<!!7,!!8>> ToTuple<T1, T2, T3, T4, T5, T6, T7, T8, T9>(System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`2<!!7,!!8>> value)
  - [Method] static System.ValueTuple`1<!!0> ToValueTuple<T1>(System.Tuple`1<!!0> value)
  - [Method] static System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`3<!!7,!!8,!!9>> ToValueTuple<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`3<!!7,!!8,!!9>> value)
  - [Method] static System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`4<!!7,!!8,!!9,!!10>> ToValueTuple<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`4<!!7,!!8,!!9,!!10>> value)
  - [Method] static System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`5<!!7,!!8,!!9,!!10,!!11>> ToValueTuple<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`5<!!7,!!8,!!9,!!10,!!11>> value)
  - [Method] static System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`6<!!7,!!8,!!9,!!10,!!11,!!12>> ToValueTuple<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`6<!!7,!!8,!!9,!!10,!!11,!!12>> value)
  - [Method] static System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`7<!!7,!!8,!!9,!!10,!!11,!!12,!!13>> ToValueTuple<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`7<!!7,!!8,!!9,!!10,!!11,!!12,!!13>> value)
  - [Method] static System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.ValueTuple`1<!!14>>> ToValueTuple<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.Tuple`1<!!14>>> value)
  - [Method] static System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.ValueTuple`2<!!14,!!15>>> ToValueTuple<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15, T16>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.Tuple`2<!!14,!!15>>> value)
  - [Method] static System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.ValueTuple`3<!!14,!!15,!!16>>> ToValueTuple<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15, T16, T17>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.Tuple`3<!!14,!!15,!!16>>> value)
  - [Method] static System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.ValueTuple`4<!!14,!!15,!!16,!!17>>> ToValueTuple<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15, T16, T17, T18>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.Tuple`4<!!14,!!15,!!16,!!17>>> value)
  - [Method] static System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.ValueTuple`5<!!14,!!15,!!16,!!17,!!18>>> ToValueTuple<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15, T16, T17, T18, T19>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.Tuple`5<!!14,!!15,!!16,!!17,!!18>>> value)
  - [Method] static System.ValueTuple`2<!!0,!!1> ToValueTuple<T1, T2>(System.Tuple`2<!!0,!!1> value)
  - [Method] static System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.ValueTuple`6<!!14,!!15,!!16,!!17,!!18,!!19>>> ToValueTuple<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15, T16, T17, T18, T19, T20>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.Tuple`6<!!14,!!15,!!16,!!17,!!18,!!19>>> value)
  - [Method] static System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.ValueTuple`7<!!14,!!15,!!16,!!17,!!18,!!19,!!20>>> ToValueTuple<T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15, T16, T17, T18, T19, T20, T21>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`8<!!7,!!8,!!9,!!10,!!11,!!12,!!13,System.Tuple`7<!!14,!!15,!!16,!!17,!!18,!!19,!!20>>> value)
  - [Method] static System.ValueTuple`3<!!0,!!1,!!2> ToValueTuple<T1, T2, T3>(System.Tuple`3<!!0,!!1,!!2> value)
  - [Method] static System.ValueTuple`4<!!0,!!1,!!2,!!3> ToValueTuple<T1, T2, T3, T4>(System.Tuple`4<!!0,!!1,!!2,!!3> value)
  - [Method] static System.ValueTuple`5<!!0,!!1,!!2,!!3,!!4> ToValueTuple<T1, T2, T3, T4, T5>(System.Tuple`5<!!0,!!1,!!2,!!3,!!4> value)
  - [Method] static System.ValueTuple`6<!!0,!!1,!!2,!!3,!!4,!!5> ToValueTuple<T1, T2, T3, T4, T5, T6>(System.Tuple`6<!!0,!!1,!!2,!!3,!!4,!!5> value)
  - [Method] static System.ValueTuple`7<!!0,!!1,!!2,!!3,!!4,!!5,!!6> ToValueTuple<T1, T2, T3, T4, T5, T6, T7>(System.Tuple`7<!!0,!!1,!!2,!!3,!!4,!!5,!!6> value)
  - [Method] static System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`1<!!7>> ToValueTuple<T1, T2, T3, T4, T5, T6, T7, T8>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`1<!!7>> value)
  - [Method] static System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`2<!!7,!!8>> ToValueTuple<T1, T2, T3, T4, T5, T6, T7, T8, T9>(System.Tuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.Tuple`2<!!7,!!8>> value)

class System.TypeAccessException  [mscorlib.dll | kept 2/4, stripped 2]
  - [Ctor] .ctor(System.String message)
  - [Ctor] .ctor(System.String message, System.Exception inner)

class System.TypeLoadException  [mscorlib.dll | kept 5/7, stripped 2]
  - [Ctor] .ctor(System.String message, System.Exception inner)
  - [PropertyAccessor] System.String get_TypeName()

struct System.TypedReference  [mscorlib.dll | kept 4/7, stripped 3]
  - [Method] static System.Type GetTargetType(System.TypedReference value)
  - [Method] static System.RuntimeTypeHandle TargetTypeToken(System.TypedReference value)
  - [Method] static System.Object ToObject(System.TypedReference value)

struct System.UInt16  [mscorlib.dll | kept 16/18, stripped 2]
  - [Method] static System.UInt16 Parse(System.String s)
  - [Method] static System.UInt16 Parse(System.String s, System.Globalization.NumberStyles style)

struct System.UIntPtr  [mscorlib.dll | kept 12/23, stripped 11]
  - [Method] static System.UIntPtr Add(System.UIntPtr pointer, System.Int32 offset)
  - [Method] static System.UIntPtr op_Addition(System.UIntPtr pointer, System.Int32 offset)
  - [Method] static System.UInt32 op_Explicit(System.UIntPtr value)
  - [Method] static System.UInt64 op_Explicit(System.UIntPtr value)
  - [Method] static System.Void* op_Explicit(System.UIntPtr value)
  - [Method] static System.UIntPtr op_Explicit(System.Void* value)
  - [Method] static System.UIntPtr op_Subtraction(System.UIntPtr pointer, System.Int32 offset)
  - [Method] static System.UIntPtr Subtract(System.UIntPtr pointer, System.Int32 offset)
  - [Method] System.Void* ToPointer()
  - [Method] System.UInt32 ToUInt32()
  - [Method] System.UInt64 ToUInt64()

class System.UnauthorizedAccessException  [mscorlib.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception inner)

delegate System.UnhandledExceptionEventHandler  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object sender, System.UnhandledExceptionEventArgs e, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.UriBuilder  [System.dll | kept 6/27, stripped 21]
  - [Ctor] .ctor()
  - [Ctor] .ctor(System.String uri)
  - [Ctor] .ctor(System.String schemeName, System.String hostName)
  - [Ctor] .ctor(System.String scheme, System.String host, System.Int32 portNumber)
  - [Ctor] .ctor(System.String scheme, System.String host, System.Int32 port, System.String pathValue)
  - [Ctor] .ctor(System.String scheme, System.String host, System.Int32 port, System.String path, System.String extraValue)
  - [PropertyAccessor] System.String get_Fragment()
  - [PropertyAccessor] System.Void set_Fragment(System.String value)
  - [PropertyAccessor] System.String get_Host()
  - [PropertyAccessor] System.Void set_Host(System.String value)
  - [PropertyAccessor] System.String get_Password()
  - [PropertyAccessor] System.Void set_Password(System.String value)
  - [PropertyAccessor] System.String get_Path()
  - [PropertyAccessor] System.Int32 get_Port()
  - [PropertyAccessor] System.Void set_Port(System.Int32 value)
  - [PropertyAccessor] System.String get_Query()
  - [PropertyAccessor] System.Void set_Query(System.String value)
  - [PropertyAccessor] System.String get_Scheme()
  - [PropertyAccessor] System.Void set_Scheme(System.String value)
  - [PropertyAccessor] System.String get_UserName()
  - [PropertyAccessor] System.Void set_UserName(System.String value)

class System.UriParser  [System.dll | kept 7/10, stripped 3]
  - [Method] static System.Boolean IsKnownScheme(System.String schemeName)
  - [Method] System.Void OnRegister(System.String schemeName, System.Int32 defaultPort)
  - [Method] static System.Void Register(System.UriParser uriParser, System.String schemeName, System.Int32 defaultPort)

class System.UriTypeConverter  [System.dll | kept 5/6, stripped 1]
  - [Method] System.Boolean IsValid(System.ComponentModel.ITypeDescriptorContext context, System.Object value)

struct System.ValueTuple  [mscorlib.dll | kept 5/14, stripped 9]
  - [Method] static System.ValueTuple Create()
  - [Method] static System.ValueTuple`1<!!0> Create<T1>(!!0 item1)
  - [Method] static System.ValueTuple`2<!!0,!!1> Create<T1, T2>(!!0 item1, !!1 item2)
  - [Method] static System.ValueTuple`3<!!0,!!1,!!2> Create<T1, T2, T3>(!!0 item1, !!1 item2, !!2 item3)
  - [Method] static System.ValueTuple`4<!!0,!!1,!!2,!!3> Create<T1, T2, T3, T4>(!!0 item1, !!1 item2, !!2 item3, !!3 item4)
  - [Method] static System.ValueTuple`5<!!0,!!1,!!2,!!3,!!4> Create<T1, T2, T3, T4, T5>(!!0 item1, !!1 item2, !!2 item3, !!3 item4, !!4 item5)
  - [Method] static System.ValueTuple`6<!!0,!!1,!!2,!!3,!!4,!!5> Create<T1, T2, T3, T4, T5, T6>(!!0 item1, !!1 item2, !!2 item3, !!3 item4, !!4 item5, !!5 item6)
  - [Method] static System.ValueTuple`7<!!0,!!1,!!2,!!3,!!4,!!5,!!6> Create<T1, T2, T3, T4, T5, T6, T7>(!!0 item1, !!1 item2, !!2 item3, !!3 item4, !!4 item5, !!5 item6, !!6 item7)
  - [Method] static System.ValueTuple`8<!!0,!!1,!!2,!!3,!!4,!!5,!!6,System.ValueTuple`1<!!7>> Create<T1, T2, T3, T4, T5, T6, T7, T8>(!!0 item1, !!1 item2, !!2 item3, !!3 item4, !!4 item5, !!5 item6, !!6 item7, !!7 item8)

class System.Version  [mscorlib.dll | kept 24/27, stripped 3]
  - [PropertyAccessor] System.Int16 get_MajorRevision()
  - [PropertyAccessor] System.Int16 get_MinorRevision()
  - [Method] static System.Boolean op_GreaterThan(System.Version v1, System.Version v2)

```

### `System.Collections`（8 个类型）

```text
class System.Collections.ArrayList  [mscorlib.dll | kept 33/54, stripped 21]
  - [PropertyAccessor] System.Int32 get_Capacity()
  - [Method] System.Int32 BinarySearch(System.Int32 index, System.Int32 count, System.Object value, System.Collections.IComparer comparer)
  - [Method] System.Int32 BinarySearch(System.Object value)
  - [Method] System.Int32 BinarySearch(System.Object value, System.Collections.IComparer comparer)
  - [Method] static System.Collections.ArrayList FixedSize(System.Collections.ArrayList list)
  - [Method] static System.Collections.IList FixedSize(System.Collections.IList list)
  - [Method] System.Collections.IEnumerator GetEnumerator(System.Int32 index, System.Int32 count)
  - [Method] System.Collections.ArrayList GetRange(System.Int32 index, System.Int32 count)
  - [Method] System.Int32 IndexOf(System.Object value, System.Int32 startIndex)
  - [Method] System.Int32 IndexOf(System.Object value, System.Int32 startIndex, System.Int32 count)
  - [Method] System.Int32 LastIndexOf(System.Object value)
  - [Method] System.Int32 LastIndexOf(System.Object value, System.Int32 startIndex)
  - [Method] System.Int32 LastIndexOf(System.Object value, System.Int32 startIndex, System.Int32 count)
  - [Method] static System.Collections.IList ReadOnly(System.Collections.IList list)
  - [Method] static System.Collections.ArrayList Repeat(System.Object value, System.Int32 count)
  - [Method] System.Void Reverse()
  - [Method] System.Void Reverse(System.Int32 index, System.Int32 count)
  - [Method] System.Void SetRange(System.Int32 index, System.Collections.ICollection c)
  - [Method] System.Void Sort()
  - [Method] static System.Collections.IList Synchronized(System.Collections.IList list)
  - [Method] System.Void TrimToSize()

class System.Collections.BitArray  [mscorlib.dll | kept 16/24, stripped 8]
  - [Ctor] .ctor(System.Boolean[] values)
  - [Ctor] .ctor(System.Byte[] bytes)
  - [Ctor] .ctor(System.Int32[] values)
  - [PropertyAccessor] System.Boolean get_IsReadOnly()
  - [Method] System.Collections.BitArray And(System.Collections.BitArray value)
  - [Method] System.Collections.BitArray Not()
  - [Method] System.Collections.BitArray Or(System.Collections.BitArray value)
  - [Method] System.Collections.BitArray Xor(System.Collections.BitArray value)

class System.Collections.CaseInsensitiveComparer  [mscorlib.dll | kept 4/5, stripped 1]
  - [PropertyAccessor] static System.Collections.CaseInsensitiveComparer get_DefaultInvariant()

class System.Collections.CaseInsensitiveHashCodeProvider  [mscorlib.dll | kept 4/5, stripped 1]
  - [PropertyAccessor] static System.Collections.CaseInsensitiveHashCodeProvider get_DefaultInvariant()

class System.Collections.CollectionBase  [mscorlib.dll | kept 16/19, stripped 3]
  - [Ctor] .ctor(System.Int32 capacity)
  - [PropertyAccessor] System.Int32 get_Capacity()
  - [PropertyAccessor] System.Void set_Capacity(System.Int32 value)

class System.Collections.Queue  [mscorlib.dll | kept 13/18, stripped 5]
  - [Method] System.Void Clear()
  - [Method] System.Boolean Contains(System.Object obj)
  - [Method] static System.Collections.Queue Synchronized(System.Collections.Queue queue)
  - [Method] System.Object[] ToArray()
  - [Method] System.Void TrimToSize()

class System.Collections.SortedList  [mscorlib.dll | kept 30/36, stripped 6]
  - [Ctor] .ctor(System.Collections.IComparer comparer, System.Int32 capacity)
  - [Ctor] .ctor(System.Collections.IDictionary d)
  - [Ctor] .ctor(System.Collections.IDictionary d, System.Collections.IComparer comparer)
  - [PropertyAccessor] System.Int32 get_Capacity()
  - [Method] System.Void SetByIndex(System.Int32 index, System.Object value)
  - [Method] System.Void TrimToSize()

class System.Collections.Stack  [mscorlib.dll | kept 12/16, stripped 4]
  - [Ctor] .ctor(System.Collections.ICollection col)
  - [Method] System.Boolean Contains(System.Object obj)
  - [Method] static System.Collections.Stack Synchronized(System.Collections.Stack stack)
  - [Method] System.Object[] ToArray()

```

### `System.Collections.Concurrent`（1 个类型）

```text
class System.Collections.Concurrent.ConcurrentQueue`1  [mscorlib.dll | kept 8/10, stripped 2]
  - [Ctor] .ctor(System.Collections.Generic.IEnumerable`1<!0> collection)
  - [Method] System.Boolean TryPeek(!0& result)

```

### `System.Collections.Generic`（3 个类型）

```text
interface System.Collections.Generic.ISet`1  [System.dll | kept 0/11, stripped 11]
  - [Method] System.Boolean Add(!0 item)
  - [Method] System.Void ExceptWith(System.Collections.Generic.IEnumerable`1<!0> other)
  - [Method] System.Void IntersectWith(System.Collections.Generic.IEnumerable`1<!0> other)
  - [Method] System.Boolean IsProperSubsetOf(System.Collections.Generic.IEnumerable`1<!0> other)
  - [Method] System.Boolean IsProperSupersetOf(System.Collections.Generic.IEnumerable`1<!0> other)
  - [Method] System.Boolean IsSubsetOf(System.Collections.Generic.IEnumerable`1<!0> other)
  - [Method] System.Boolean IsSupersetOf(System.Collections.Generic.IEnumerable`1<!0> other)
  - [Method] System.Boolean Overlaps(System.Collections.Generic.IEnumerable`1<!0> other)
  - [Method] System.Boolean SetEquals(System.Collections.Generic.IEnumerable`1<!0> other)
  - [Method] System.Void SymmetricExceptWith(System.Collections.Generic.IEnumerable`1<!0> other)
  - [Method] System.Void UnionWith(System.Collections.Generic.IEnumerable`1<!0> other)

class System.Collections.Generic.KeyNotFoundException  [mscorlib.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.Collections.Generic.SortedList`2  [System.dll | kept 18/25, stripped 7]
  - [Ctor] .ctor(System.Collections.Generic.IComparer`1<!0> comparer)
  - [Ctor] .ctor(System.Collections.Generic.IDictionary`2<!0,!1> dictionary)
  - [Ctor] .ctor(System.Collections.Generic.IDictionary`2<!0,!1> dictionary, System.Collections.Generic.IComparer`1<!0> comparer)
  - [Ctor] .ctor(System.Int32 capacity, System.Collections.Generic.IComparer`1<!0> comparer)
  - [PropertyAccessor] System.Int32 get_Capacity()
  - [PropertyAccessor] System.Collections.Generic.IComparer`1<!0> get_Comparer()
  - [Method] System.Void TrimExcess()

```

### `System.Collections.ObjectModel`（3 个类型）

```text
class System.Collections.ObjectModel.KeyedCollection`2  [mscorlib.dll | kept 12/14, stripped 2]
  - [PropertyAccessor] System.Collections.Generic.IEqualityComparer`1<!0> get_Comparer()
  - [Method] System.Void ChangeItemKey(!1 item, !0 newKey)

class System.Collections.ObjectModel.ReadOnlyCollection`1  [mscorlib.dll | kept 7/8, stripped 1]
  - [PropertyAccessor] System.Collections.Generic.IList`1<!0> get_Items()

class System.Collections.ObjectModel.ReadOnlyDictionary`2  [mscorlib.dll | kept 8/9, stripped 1]
  - [PropertyAccessor] System.Collections.Generic.IDictionary`2<!0,!1> get_Dictionary()

```

### `System.Collections.Specialized`（8 个类型）

```text
struct System.Collections.Specialized.BitVector32  [System.dll | kept 8/15, stripped 7]
  - [Ctor] .ctor(System.Collections.Specialized.BitVector32 value)
  - [Ctor] .ctor(System.Int32 data)
  - [PropertyAccessor] System.Int32 get_Data()
  - [PropertyAccessor] System.Int32 get_Item(System.Collections.Specialized.BitVector32+Section section)
  - [PropertyAccessor] System.Void set_Item(System.Collections.Specialized.BitVector32+Section section, System.Int32 value)
  - [Method] static System.Collections.Specialized.BitVector32+Section CreateSection(System.Int16 maxValue)
  - [Method] static System.Collections.Specialized.BitVector32+Section CreateSection(System.Int16 maxValue, System.Collections.Specialized.BitVector32+Section previous)

class System.Collections.Specialized.NameObjectCollectionBase  [System.dll | kept 16/27, stripped 11]
  - [Ctor] .ctor(System.Collections.IHashCodeProvider hashProvider, System.Collections.IComparer comparer)
  - [Ctor] .ctor(System.Int32 capacity)
  - [Ctor] .ctor(System.Int32 capacity, System.Collections.IHashCodeProvider hashProvider, System.Collections.IComparer comparer)
  - [PropertyAccessor] System.Void set_IsReadOnly(System.Boolean value)
  - [PropertyAccessor] System.Collections.Specialized.NameObjectCollectionBase+KeysCollection get_Keys()
  - [Method] System.Void BaseClear()
  - [Method] System.Object[] BaseGetAllValues()
  - [Method] System.Object[] BaseGetAllValues(System.Type type)
  - [Method] System.Boolean BaseHasKeys()
  - [Method] System.Void BaseRemoveAt(System.Int32 index)
  - [Method] System.Void BaseSet(System.Int32 index, System.Object value)

class System.Collections.Specialized.NameValueCollection  [System.dll | kept 14/26, stripped 12]
  - [Ctor] .ctor(System.Collections.IEqualityComparer equalityComparer)
  - [Ctor] .ctor(System.Collections.IHashCodeProvider hashProvider, System.Collections.IComparer comparer)
  - [Ctor] .ctor(System.Collections.Specialized.NameValueCollection col)
  - [Ctor] .ctor(System.Int32 capacity)
  - [Ctor] .ctor(System.Int32 capacity, System.Collections.IHashCodeProvider hashProvider, System.Collections.IComparer comparer)
  - [Ctor] .ctor(System.Int32 capacity, System.Collections.Specialized.NameValueCollection col)
  - [PropertyAccessor] System.String get_Item(System.Int32 index)
  - [Method] System.Void Add(System.Collections.Specialized.NameValueCollection c)
  - [Method] System.Void Clear()
  - [Method] System.Void CopyTo(System.Array dest, System.Int32 index)
  - [Method] System.String[] GetValues(System.Int32 index)
  - [Method] System.Boolean HasKeys()

class System.Collections.Specialized.NotifyCollectionChangedEventArgs  [System.dll | kept 4/16, stripped 12]
  - [Ctor] .ctor(System.Collections.Specialized.NotifyCollectionChangedAction action, System.Collections.IList changedItems)
  - [Ctor] .ctor(System.Collections.Specialized.NotifyCollectionChangedAction action, System.Collections.IList newItems, System.Collections.IList oldItems)
  - [Ctor] .ctor(System.Collections.Specialized.NotifyCollectionChangedAction action, System.Collections.IList changedItems, System.Int32 startingIndex)
  - [Ctor] .ctor(System.Collections.Specialized.NotifyCollectionChangedAction action, System.Collections.IList changedItems, System.Int32 index, System.Int32 oldIndex)
  - [Ctor] .ctor(System.Collections.Specialized.NotifyCollectionChangedAction action, System.Object changedItem)
  - [Ctor] .ctor(System.Collections.Specialized.NotifyCollectionChangedAction action, System.Object changedItem, System.Int32 index, System.Int32 oldIndex)
  - [Ctor] .ctor(System.Collections.Specialized.NotifyCollectionChangedAction action, System.Object newItem, System.Object oldItem)
  - [PropertyAccessor] System.Collections.Specialized.NotifyCollectionChangedAction get_Action()
  - [PropertyAccessor] System.Collections.IList get_NewItems()
  - [PropertyAccessor] System.Int32 get_NewStartingIndex()
  - [PropertyAccessor] System.Collections.IList get_OldItems()
  - [PropertyAccessor] System.Int32 get_OldStartingIndex()

delegate System.Collections.Specialized.NotifyCollectionChangedEventHandler  [System.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.Collections.Specialized.OrderedDictionary  [System.dll | kept 18/24, stripped 6]
  - [Ctor] .ctor(System.Collections.IEqualityComparer comparer)
  - [PropertyAccessor] System.Object get_Item(System.Int32 index)
  - [PropertyAccessor] System.Void set_Item(System.Int32 index, System.Object value)
  - [Method] System.Collections.Specialized.OrderedDictionary AsReadOnly()
  - [Method] System.Void Insert(System.Int32 index, System.Object key, System.Object value)
  - [Method] System.Void RemoveAt(System.Int32 index)

class System.Collections.Specialized.StringCollection  [System.dll | kept 14/17, stripped 3]
  - [PropertyAccessor] System.Boolean get_IsReadOnly()
  - [Method] System.Void AddRange(System.String[] value)
  - [Method] System.Collections.Specialized.StringEnumerator GetEnumerator()

class System.Collections.Specialized.StringDictionary  [System.dll | kept 3/15, stripped 12]
  - [PropertyAccessor] System.Int32 get_Count()
  - [PropertyAccessor] System.Boolean get_IsSynchronized()
  - [PropertyAccessor] System.String get_Item(System.String key)
  - [PropertyAccessor] System.Void set_Item(System.String key, System.String value)
  - [PropertyAccessor] System.Collections.ICollection get_Keys()
  - [PropertyAccessor] System.Object get_SyncRoot()
  - [PropertyAccessor] System.Collections.ICollection get_Values()
  - [Method] System.Void Clear()
  - [Method] System.Boolean ContainsKey(System.String key)
  - [Method] System.Boolean ContainsValue(System.String value)
  - [Method] System.Void CopyTo(System.Array array, System.Int32 index)
  - [Method] System.Void Remove(System.String key)

```

### `System.ComponentModel`（50 个类型）

```text
class System.ComponentModel.ArrayConverter  [System.dll | kept 2/4, stripped 2]
  - [Method] System.ComponentModel.PropertyDescriptorCollection GetProperties(System.ComponentModel.ITypeDescriptorContext context, System.Object value, System.Attribute[] attributes)
  - [Method] System.Boolean GetPropertiesSupported(System.ComponentModel.ITypeDescriptorContext context)

class System.ComponentModel.AttributeCollection  [System.dll | kept 9/15, stripped 6]
  - [Ctor] .ctor()
  - [PropertyAccessor] System.Attribute get_Item(System.Int32 index)
  - [Method] System.Boolean Contains(System.Attribute[] attributes)
  - [Method] static System.ComponentModel.AttributeCollection FromExisting(System.ComponentModel.AttributeCollection existing, System.Attribute[] newAttributes)
  - [Method] System.Boolean Matches(System.Attribute attribute)
  - [Method] System.Boolean Matches(System.Attribute[] attributes)

class System.ComponentModel.AttributeProviderAttribute  [System.dll | kept 2/5, stripped 3]
  - [Ctor] .ctor(System.String typeName)
  - [Ctor] .ctor(System.String typeName, System.String propertyName)
  - [Ctor] .ctor(System.Type type)

class System.ComponentModel.BooleanConverter  [System.dll | kept 5/6, stripped 1]
  - [Method] System.Boolean GetStandardValuesExclusive(System.ComponentModel.ITypeDescriptorContext context)

delegate System.ComponentModel.CollectionChangeEventHandler  [System.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object sender, System.ComponentModel.CollectionChangeEventArgs e, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.ComponentModel.CollectionConverter  [System.dll | kept 2/4, stripped 2]
  - [Method] System.ComponentModel.PropertyDescriptorCollection GetProperties(System.ComponentModel.ITypeDescriptorContext context, System.Object value, System.Attribute[] attributes)
  - [Method] System.Boolean GetPropertiesSupported(System.ComponentModel.ITypeDescriptorContext context)

class System.ComponentModel.Component  [System.dll | kept 9/14, stripped 5]
  - [PropertyAccessor] System.ComponentModel.IContainer get_Container()
  - [PropertyAccessor] System.ComponentModel.EventHandlerList get_Events()
  - [PropertyAccessor] System.Void set_Site(System.ComponentModel.ISite value)
  - [EventAccessor] System.Void add_Disposed(System.EventHandler value)
  - [EventAccessor] System.Void remove_Disposed(System.EventHandler value)

class System.ComponentModel.ComponentCollection  [System.dll | kept 1/4, stripped 3]
  - [Ctor] .ctor(System.ComponentModel.IComponent[] components)
  - [PropertyAccessor] System.ComponentModel.IComponent get_Item(System.Int32 index)
  - [Method] System.Void CopyTo(System.ComponentModel.IComponent[] array, System.Int32 index)

class System.ComponentModel.ComponentConverter  [System.dll | kept 1/3, stripped 2]
  - [Method] System.ComponentModel.PropertyDescriptorCollection GetProperties(System.ComponentModel.ITypeDescriptorContext context, System.Object value, System.Attribute[] attributes)
  - [Method] System.Boolean GetPropertiesSupported(System.ComponentModel.ITypeDescriptorContext context)

class System.ComponentModel.CultureInfoConverter  [System.dll | kept 8/9, stripped 1]
  - [Method] System.Boolean GetStandardValuesExclusive(System.ComponentModel.ITypeDescriptorContext context)

class System.ComponentModel.CustomTypeDescriptor  [System.dll | kept 6/14, stripped 8]
  - [Ctor] .ctor(System.ComponentModel.ICustomTypeDescriptor parent)
  - [Method] System.String GetClassName()
  - [Method] System.String GetComponentName()
  - [Method] System.ComponentModel.EventDescriptor GetDefaultEvent()
  - [Method] System.ComponentModel.PropertyDescriptor GetDefaultProperty()
  - [Method] System.Object GetEditor(System.Type editorBaseType)
  - [Method] System.ComponentModel.EventDescriptorCollection GetEvents()
  - [Method] System.ComponentModel.EventDescriptorCollection GetEvents(System.Attribute[] attributes)

class System.ComponentModel.DefaultValueAttribute  [System.dll | kept 8/15, stripped 7]
  - [Ctor] .ctor(System.Byte value)
  - [Ctor] .ctor(System.Char value)
  - [Ctor] .ctor(System.Double value)
  - [Ctor] .ctor(System.Int16 value)
  - [Ctor] .ctor(System.Single value)
  - [Ctor] .ctor(System.Type type, System.String value)
  - [Method] System.Void SetValue(System.Object value)

class System.ComponentModel.DesignTimeVisibleAttribute  [System.dll | kept 8/9, stripped 1]
  - [Ctor] .ctor()

class System.ComponentModel.EditorAttribute  [System.dll | kept 6/9, stripped 3]
  - [Ctor] .ctor()
  - [Ctor] .ctor(System.String typeName, System.Type baseType)
  - [Ctor] .ctor(System.Type type, System.Type baseType)

class System.ComponentModel.EnumConverter  [System.dll | kept 8/13, stripped 5]
  - [PropertyAccessor] System.Type get_EnumType()
  - [PropertyAccessor] System.ComponentModel.TypeConverter+StandardValuesCollection get_Values()
  - [PropertyAccessor] System.Void set_Values(System.ComponentModel.TypeConverter+StandardValuesCollection value)
  - [Method] System.Boolean GetStandardValuesExclusive(System.ComponentModel.ITypeDescriptorContext context)
  - [Method] System.Boolean IsValid(System.ComponentModel.ITypeDescriptorContext context, System.Object value)

class System.ComponentModel.EventDescriptor  [System.dll | kept 0/8, stripped 8]
  - [Ctor] .ctor(System.ComponentModel.MemberDescriptor descr)
  - [Ctor] .ctor(System.ComponentModel.MemberDescriptor descr, System.Attribute[] attrs)
  - [Ctor] .ctor(System.String name, System.Attribute[] attrs)
  - [PropertyAccessor] System.Type get_ComponentType()
  - [PropertyAccessor] System.Type get_EventType()
  - [PropertyAccessor] System.Boolean get_IsMulticast()
  - [Method] System.Void AddEventHandler(System.Object component, System.Delegate value)
  - [Method] System.Void RemoveEventHandler(System.Object component, System.Delegate value)

class System.ComponentModel.EventDescriptorCollection  [System.dll | kept 15/21, stripped 6]
  - [PropertyAccessor] System.ComponentModel.EventDescriptor get_Item(System.String name)
  - [Method] System.ComponentModel.EventDescriptor Find(System.String name, System.Boolean ignoreCase)
  - [Method] System.ComponentModel.EventDescriptorCollection Sort()
  - [Method] System.ComponentModel.EventDescriptorCollection Sort(System.Collections.IComparer comparer)
  - [Method] System.ComponentModel.EventDescriptorCollection Sort(System.String[] names)
  - [Method] System.ComponentModel.EventDescriptorCollection Sort(System.String[] names, System.Collections.IComparer comparer)

class System.ComponentModel.EventHandlerList  [System.dll | kept 1/7, stripped 6]
  - [Ctor] .ctor()
  - [PropertyAccessor] System.Void set_Item(System.Object key, System.Delegate value)
  - [Method] System.Void AddHandler(System.Object key, System.Delegate value)
  - [Method] System.Void AddHandlers(System.ComponentModel.EventHandlerList listToAddFrom)
  - [Method] System.Void Dispose()
  - [Method] System.Void RemoveHandler(System.Object key, System.Delegate value)

class System.ComponentModel.ExpandableObjectConverter  [System.dll | kept 1/3, stripped 2]
  - [Method] System.ComponentModel.PropertyDescriptorCollection GetProperties(System.ComponentModel.ITypeDescriptorContext context, System.Object value, System.Attribute[] attributes)
  - [Method] System.Boolean GetPropertiesSupported(System.ComponentModel.ITypeDescriptorContext context)

interface System.ComponentModel.IBindingList  [System.dll | kept 0/17, stripped 17]
  - [PropertyAccessor] System.Boolean get_AllowEdit()
  - [PropertyAccessor] System.Boolean get_AllowNew()
  - [PropertyAccessor] System.Boolean get_AllowRemove()
  - [PropertyAccessor] System.Boolean get_IsSorted()
  - [PropertyAccessor] System.ComponentModel.ListSortDirection get_SortDirection()
  - [PropertyAccessor] System.ComponentModel.PropertyDescriptor get_SortProperty()
  - [PropertyAccessor] System.Boolean get_SupportsChangeNotification()
  - [PropertyAccessor] System.Boolean get_SupportsSearching()
  - [PropertyAccessor] System.Boolean get_SupportsSorting()
  - [EventAccessor] System.Void add_ListChanged(System.ComponentModel.ListChangedEventHandler value)
  - [EventAccessor] System.Void remove_ListChanged(System.ComponentModel.ListChangedEventHandler value)
  - [Method] System.Void AddIndex(System.ComponentModel.PropertyDescriptor property)
  - [Method] System.Object AddNew()
  - [Method] System.Void ApplySort(System.ComponentModel.PropertyDescriptor property, System.ComponentModel.ListSortDirection direction)
  - [Method] System.Int32 Find(System.ComponentModel.PropertyDescriptor property, System.Object key)
  - [Method] System.Void RemoveIndex(System.ComponentModel.PropertyDescriptor property)
  - [Method] System.Void RemoveSort()

interface System.ComponentModel.IComponent  [System.dll | kept 1/4, stripped 3]
  - [PropertyAccessor] System.Void set_Site(System.ComponentModel.ISite value)
  - [EventAccessor] System.Void add_Disposed(System.EventHandler value)
  - [EventAccessor] System.Void remove_Disposed(System.EventHandler value)

interface System.ComponentModel.IContainer  [System.dll | kept 2/4, stripped 2]
  - [Method] System.Void Add(System.ComponentModel.IComponent component)
  - [Method] System.Void Add(System.ComponentModel.IComponent component, System.String name)

interface System.ComponentModel.ICustomTypeDescriptor  [System.dll | kept 5/12, stripped 7]
  - [Method] System.String GetClassName()
  - [Method] System.String GetComponentName()
  - [Method] System.ComponentModel.EventDescriptor GetDefaultEvent()
  - [Method] System.ComponentModel.PropertyDescriptor GetDefaultProperty()
  - [Method] System.Object GetEditor(System.Type editorBaseType)
  - [Method] System.ComponentModel.EventDescriptorCollection GetEvents()
  - [Method] System.ComponentModel.EventDescriptorCollection GetEvents(System.Attribute[] attributes)

interface System.ComponentModel.ISite  [System.dll | kept 3/5, stripped 2]
  - [PropertyAccessor] System.ComponentModel.IComponent get_Component()
  - [PropertyAccessor] System.Void set_Name(System.String value)

interface System.ComponentModel.ISynchronizeInvoke  [System.dll | kept 2/4, stripped 2]
  - [Method] System.Object EndInvoke(System.IAsyncResult result)
  - [Method] System.Object Invoke(System.Delegate method, System.Object[] args)

interface System.ComponentModel.ITypeDescriptorContext  [System.dll | kept 1/5, stripped 4]
  - [PropertyAccessor] System.Object get_Instance()
  - [PropertyAccessor] System.ComponentModel.PropertyDescriptor get_PropertyDescriptor()
  - [Method] System.Void OnComponentChanged()
  - [Method] System.Boolean OnComponentChanging()

class System.ComponentModel.InvalidEnumArgumentException  [System.dll | kept 3/5, stripped 2]
  - [Ctor] .ctor(System.String message, System.Exception innerException)
  - [Ctor] .ctor(System.String argumentName, System.Int32 invalidValue, System.Type enumClass)

class System.ComponentModel.ListBindableAttribute  [System.dll | kept 8/9, stripped 1]
  - [Ctor] .ctor(System.ComponentModel.BindableSupport flags)

class System.ComponentModel.ListChangedEventArgs  [System.dll | kept 7/8, stripped 1]
  - [PropertyAccessor] System.ComponentModel.PropertyDescriptor get_PropertyDescriptor()

delegate System.ComponentModel.ListChangedEventHandler  [System.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object sender, System.ComponentModel.ListChangedEventArgs e, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.ComponentModel.MarshalByValueComponent  [System.dll | kept 7/13, stripped 6]
  - [PropertyAccessor] System.ComponentModel.IContainer get_Container()
  - [PropertyAccessor] System.Boolean get_DesignMode()
  - [PropertyAccessor] System.ComponentModel.EventHandlerList get_Events()
  - [PropertyAccessor] System.Void set_Site(System.ComponentModel.ISite value)
  - [EventAccessor] System.Void add_Disposed(System.EventHandler value)
  - [EventAccessor] System.Void remove_Disposed(System.EventHandler value)

class System.ComponentModel.MemberDescriptor  [System.dll | kept 16/23, stripped 7]
  - [Ctor] .ctor(System.ComponentModel.MemberDescriptor descr)
  - [Ctor] .ctor(System.String name)
  - [PropertyAccessor] System.String get_Category()
  - [PropertyAccessor] System.String get_Description()
  - [PropertyAccessor] System.Boolean get_DesignTimeOnly()
  - [PropertyAccessor] System.Boolean get_IsBrowsable()
  - [Method] static System.Object GetInvokee(System.Type componentClass, System.Object component)

class System.ComponentModel.NullableConverter  [System.dll | kept 10/16, stripped 6]
  - [Method] System.Object CreateInstance(System.ComponentModel.ITypeDescriptorContext context, System.Collections.IDictionary propertyValues)
  - [Method] System.Boolean GetCreateInstanceSupported(System.ComponentModel.ITypeDescriptorContext context)
  - [Method] System.ComponentModel.PropertyDescriptorCollection GetProperties(System.ComponentModel.ITypeDescriptorContext context, System.Object value, System.Attribute[] attributes)
  - [Method] System.Boolean GetPropertiesSupported(System.ComponentModel.ITypeDescriptorContext context)
  - [Method] System.Boolean GetStandardValuesExclusive(System.ComponentModel.ITypeDescriptorContext context)
  - [Method] System.Boolean IsValid(System.ComponentModel.ITypeDescriptorContext context, System.Object value)

class System.ComponentModel.PropertyChangedEventArgs  [System.dll | kept 1/2, stripped 1]
  - [PropertyAccessor] System.String get_PropertyName()

delegate System.ComponentModel.PropertyChangedEventHandler  [System.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object sender, System.ComponentModel.PropertyChangedEventArgs e, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.ComponentModel.PropertyChangingEventArgs  [System.dll | kept 1/2, stripped 1]
  - [PropertyAccessor] System.String get_PropertyName()

delegate System.ComponentModel.PropertyChangingEventHandler  [System.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object sender, System.ComponentModel.PropertyChangingEventArgs e, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.ComponentModel.PropertyDescriptor  [System.dll | kept 16/30, stripped 14]
  - [Ctor] .ctor(System.ComponentModel.MemberDescriptor descr)
  - [PropertyAccessor] System.Boolean get_IsLocalizable()
  - [PropertyAccessor] System.ComponentModel.DesignerSerializationVisibility get_SerializationVisibility()
  - [PropertyAccessor] System.Boolean get_SupportsChangeEvents()
  - [Method] System.Void AddValueChanged(System.Object component, System.EventHandler handler)
  - [Method] System.Boolean CanResetValue(System.Object component)
  - [Method] System.ComponentModel.PropertyDescriptorCollection GetChildProperties()
  - [Method] System.ComponentModel.PropertyDescriptorCollection GetChildProperties(System.Attribute[] filter)
  - [Method] System.ComponentModel.PropertyDescriptorCollection GetChildProperties(System.Object instance)
  - [Method] System.ComponentModel.PropertyDescriptorCollection GetChildProperties(System.Object instance, System.Attribute[] filter)
  - [Method] System.Object GetEditor(System.Type editorBaseType)
  - [Method] System.EventHandler GetValueChangedHandler(System.Object component)
  - [Method] System.Void RemoveValueChanged(System.Object component, System.EventHandler handler)
  - [Method] System.Void ResetValue(System.Object component)

class System.ComponentModel.PropertyDescriptorCollection  [System.dll | kept 18/22, stripped 4]
  - [Method] System.ComponentModel.PropertyDescriptorCollection Sort()
  - [Method] System.ComponentModel.PropertyDescriptorCollection Sort(System.Collections.IComparer comparer)
  - [Method] System.ComponentModel.PropertyDescriptorCollection Sort(System.String[] names)
  - [Method] System.ComponentModel.PropertyDescriptorCollection Sort(System.String[] names, System.Collections.IComparer comparer)

class System.ComponentModel.ProvidePropertyAttribute  [System.dll | kept 5/7, stripped 2]
  - [Ctor] .ctor(System.String propertyName, System.String receiverTypeName)
  - [Ctor] .ctor(System.String propertyName, System.Type receiverType)

class System.ComponentModel.ReferenceConverter  [System.dll | kept 7/8, stripped 1]
  - [Method] System.Boolean GetStandardValuesExclusive(System.ComponentModel.ITypeDescriptorContext context)

class System.ComponentModel.RefreshEventArgs  [System.dll | kept 1/4, stripped 3]
  - [Ctor] .ctor(System.Object componentChanged)
  - [PropertyAccessor] System.Object get_ComponentChanged()
  - [PropertyAccessor] System.Type get_TypeChanged()

delegate System.ComponentModel.RefreshEventHandler  [System.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.ComponentModel.RefreshEventArgs e, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.ComponentModel.ToolboxItemAttribute  [System.dll | kept 8/10, stripped 2]
  - [Ctor] .ctor(System.Type toolboxItemType)
  - [PropertyAccessor] System.Type get_ToolboxItemType()

class System.ComponentModel.TypeConverter  [System.dll | kept 17/39, stripped 22]
  - [Method] System.Object ConvertFrom(System.Object value)
  - [Method] System.Object ConvertFromInvariantString(System.ComponentModel.ITypeDescriptorContext context, System.String text)
  - [Method] System.Object ConvertFromString(System.ComponentModel.ITypeDescriptorContext context, System.String text)
  - [Method] System.Object ConvertFromString(System.String text)
  - [Method] System.Object ConvertTo(System.Object value, System.Type destinationType)
  - [Method] System.String ConvertToString(System.ComponentModel.ITypeDescriptorContext context, System.Object value)
  - [Method] System.Object CreateInstance(System.Collections.IDictionary propertyValues)
  - [Method] System.Object CreateInstance(System.ComponentModel.ITypeDescriptorContext context, System.Collections.IDictionary propertyValues)
  - [Method] System.Boolean GetCreateInstanceSupported()
  - [Method] System.Boolean GetCreateInstanceSupported(System.ComponentModel.ITypeDescriptorContext context)
  - [Method] System.ComponentModel.PropertyDescriptorCollection GetProperties(System.ComponentModel.ITypeDescriptorContext context, System.Object value)
  - [Method] System.ComponentModel.PropertyDescriptorCollection GetProperties(System.ComponentModel.ITypeDescriptorContext context, System.Object value, System.Attribute[] attributes)
  - [Method] System.ComponentModel.PropertyDescriptorCollection GetProperties(System.Object value)
  - [Method] System.Boolean GetPropertiesSupported()
  - [Method] System.Boolean GetPropertiesSupported(System.ComponentModel.ITypeDescriptorContext context)
  - [Method] System.Collections.ICollection GetStandardValues()
  - [Method] System.Boolean GetStandardValuesExclusive()
  - [Method] System.Boolean GetStandardValuesExclusive(System.ComponentModel.ITypeDescriptorContext context)
  - [Method] System.Boolean GetStandardValuesSupported()
  - [Method] System.Boolean IsValid(System.ComponentModel.ITypeDescriptorContext context, System.Object value)
  - [Method] System.Boolean IsValid(System.Object value)
  - [Method] System.ComponentModel.PropertyDescriptorCollection SortProperties(System.ComponentModel.PropertyDescriptorCollection props, System.String[] names)

class System.ComponentModel.TypeConverter+StandardValuesCollection  [System.dll | kept 4/5, stripped 1]
  - [PropertyAccessor] System.Object get_Item(System.Int32 index)

class System.ComponentModel.TypeDescriptionProvider  [System.dll | kept 10/15, stripped 5]
  - [Ctor] .ctor(System.ComponentModel.TypeDescriptionProvider parent)
  - [Method] System.String GetFullComponentName(System.Object component)
  - [Method] System.Type GetReflectionType(System.Object instance)
  - [Method] System.Type GetRuntimeType(System.Type reflectionType)
  - [Method] System.Boolean IsSupportedType(System.Type type)

class System.ComponentModel.TypeDescriptionProviderAttribute  [System.dll | kept 2/3, stripped 1]
  - [Ctor] .ctor(System.Type type)

class System.ComponentModel.TypeDescriptor  [System.dll | kept 14/69, stripped 55]
  - [PropertyAccessor] static System.ComponentModel.IComNativeDescriptorHandler get_ComNativeDescriptorHandler()
  - [PropertyAccessor] static System.Void set_ComNativeDescriptorHandler(System.ComponentModel.IComNativeDescriptorHandler value)
  - [EventAccessor] static System.Void add_Refreshed(System.ComponentModel.RefreshEventHandler value)
  - [EventAccessor] static System.Void remove_Refreshed(System.ComponentModel.RefreshEventHandler value)
  - [Method] static System.ComponentModel.TypeDescriptionProvider AddAttributes(System.Object instance, System.Attribute[] attributes)
  - [Method] static System.ComponentModel.TypeDescriptionProvider AddAttributes(System.Type type, System.Attribute[] attributes)
  - [Method] static System.Void AddEditorTable(System.Type editorBaseType, System.Collections.Hashtable table)
  - [Method] static System.Void AddProvider(System.ComponentModel.TypeDescriptionProvider provider, System.Object instance)
  - [Method] static System.Void AddProviderTransparent(System.ComponentModel.TypeDescriptionProvider provider, System.Object instance)
  - [Method] static System.Void AddProviderTransparent(System.ComponentModel.TypeDescriptionProvider provider, System.Type type)
  - [Method] static System.Void CreateAssociation(System.Object primary, System.Object secondary)
  - [Method] static System.ComponentModel.Design.IDesigner CreateDesigner(System.ComponentModel.IComponent component, System.Type designerBaseType)
  - [Method] static System.ComponentModel.EventDescriptor CreateEvent(System.Type componentType, System.ComponentModel.EventDescriptor oldEventDescriptor, System.Attribute[] attributes)
  - [Method] static System.ComponentModel.EventDescriptor CreateEvent(System.Type componentType, System.String name, System.Type type, System.Attribute[] attributes)
  - [Method] static System.ComponentModel.PropertyDescriptor CreateProperty(System.Type componentType, System.ComponentModel.PropertyDescriptor oldPropertyDescriptor, System.Attribute[] attributes)
  - [Method] static System.ComponentModel.PropertyDescriptor CreateProperty(System.Type componentType, System.String name, System.Type type, System.Attribute[] attributes)
  - [Method] static System.String GetClassName(System.Object component)
  - [Method] static System.String GetClassName(System.Object component, System.Boolean noCustomTypeDesc)
  - [Method] static System.String GetClassName(System.Type componentType)
  - [Method] static System.String GetComponentName(System.Object component)
  - [Method] static System.String GetComponentName(System.Object component, System.Boolean noCustomTypeDesc)
  - [Method] static System.ComponentModel.TypeConverter GetConverter(System.Object component)
  - [Method] static System.ComponentModel.TypeConverter GetConverter(System.Object component, System.Boolean noCustomTypeDesc)
  - [Method] static System.ComponentModel.EventDescriptor GetDefaultEvent(System.Object component)
  - [Method] static System.ComponentModel.EventDescriptor GetDefaultEvent(System.Object component, System.Boolean noCustomTypeDesc)
  - [Method] static System.ComponentModel.EventDescriptor GetDefaultEvent(System.Type componentType)
  - [Method] static System.ComponentModel.PropertyDescriptor GetDefaultProperty(System.Object component)
  - [Method] static System.ComponentModel.PropertyDescriptor GetDefaultProperty(System.Object component, System.Boolean noCustomTypeDesc)
  - [Method] static System.ComponentModel.PropertyDescriptor GetDefaultProperty(System.Type componentType)
  - [Method] static System.Object GetEditor(System.Object component, System.Type editorBaseType)
  - [Method] static System.Object GetEditor(System.Object component, System.Type editorBaseType, System.Boolean noCustomTypeDesc)
  - [Method] static System.Object GetEditor(System.Type type, System.Type editorBaseType)
  - [Method] static System.ComponentModel.EventDescriptorCollection GetEvents(System.Object component)
  - [Method] static System.ComponentModel.EventDescriptorCollection GetEvents(System.Object component, System.Attribute[] attributes)
  - [Method] static System.ComponentModel.EventDescriptorCollection GetEvents(System.Object component, System.Attribute[] attributes, System.Boolean noCustomTypeDesc)
  - [Method] static System.ComponentModel.EventDescriptorCollection GetEvents(System.Object component, System.Boolean noCustomTypeDesc)
  - [Method] static System.ComponentModel.EventDescriptorCollection GetEvents(System.Type componentType)
  - [Method] static System.ComponentModel.EventDescriptorCollection GetEvents(System.Type componentType, System.Attribute[] attributes)
  - [Method] static System.String GetFullComponentName(System.Object component)
  - [Method] static System.ComponentModel.PropertyDescriptorCollection GetProperties(System.Object component, System.Attribute[] attributes)
  - [Method] static System.ComponentModel.PropertyDescriptorCollection GetProperties(System.Object component, System.Attribute[] attributes, System.Boolean noCustomTypeDesc)
  - [Method] static System.ComponentModel.PropertyDescriptorCollection GetProperties(System.Type componentType)
  - [Method] static System.ComponentModel.PropertyDescriptorCollection GetProperties(System.Type componentType, System.Attribute[] attributes)
  - [Method] static System.ComponentModel.TypeDescriptionProvider GetProvider(System.Object instance)
  - [Method] static System.ComponentModel.TypeDescriptionProvider GetProvider(System.Type type)
  - [Method] static System.Type GetReflectionType(System.Object instance)
  - [Method] static System.Void Refresh(System.Object component)
  - [Method] static System.Void Refresh(System.Reflection.Assembly assembly)
  - [Method] static System.Void Refresh(System.Reflection.Module module)
  - [Method] static System.Void RemoveAssociation(System.Object primary, System.Object secondary)
  - [Method] static System.Void RemoveAssociations(System.Object primary)
  - [Method] static System.Void RemoveProvider(System.ComponentModel.TypeDescriptionProvider provider, System.Object instance)
  - [Method] static System.Void RemoveProvider(System.ComponentModel.TypeDescriptionProvider provider, System.Type type)
  - [Method] static System.Void RemoveProviderTransparent(System.ComponentModel.TypeDescriptionProvider provider, System.Object instance)
  - [Method] static System.Void RemoveProviderTransparent(System.ComponentModel.TypeDescriptionProvider provider, System.Type type)

class System.ComponentModel.UInt64Converter  [System.dll | kept 0/1, stripped 1]
  - [Ctor] .ctor()

```

### `System.ComponentModel.Design`（6 个类型）

```text
class System.ComponentModel.Design.CheckoutException  [System.dll | kept 4/6, stripped 2]
  - [Ctor] .ctor(System.String message)
  - [Ctor] .ctor(System.String message, System.Exception innerException)

interface System.ComponentModel.Design.IComponentChangeService  [System.dll | kept 2/16, stripped 14]
  - [EventAccessor] System.Void add_ComponentAdded(System.ComponentModel.Design.ComponentEventHandler value)
  - [EventAccessor] System.Void remove_ComponentAdded(System.ComponentModel.Design.ComponentEventHandler value)
  - [EventAccessor] System.Void add_ComponentAdding(System.ComponentModel.Design.ComponentEventHandler value)
  - [EventAccessor] System.Void remove_ComponentAdding(System.ComponentModel.Design.ComponentEventHandler value)
  - [EventAccessor] System.Void add_ComponentChanged(System.ComponentModel.Design.ComponentChangedEventHandler value)
  - [EventAccessor] System.Void remove_ComponentChanged(System.ComponentModel.Design.ComponentChangedEventHandler value)
  - [EventAccessor] System.Void add_ComponentChanging(System.ComponentModel.Design.ComponentChangingEventHandler value)
  - [EventAccessor] System.Void remove_ComponentChanging(System.ComponentModel.Design.ComponentChangingEventHandler value)
  - [EventAccessor] System.Void add_ComponentRemoved(System.ComponentModel.Design.ComponentEventHandler value)
  - [EventAccessor] System.Void remove_ComponentRemoved(System.ComponentModel.Design.ComponentEventHandler value)
  - [EventAccessor] System.Void add_ComponentRemoving(System.ComponentModel.Design.ComponentEventHandler value)
  - [EventAccessor] System.Void remove_ComponentRemoving(System.ComponentModel.Design.ComponentEventHandler value)
  - [EventAccessor] System.Void add_ComponentRename(System.ComponentModel.Design.ComponentRenameEventHandler value)
  - [EventAccessor] System.Void remove_ComponentRename(System.ComponentModel.Design.ComponentRenameEventHandler value)

interface System.ComponentModel.Design.IDesigner  [System.dll | kept 0/4, stripped 4]
  - [PropertyAccessor] System.ComponentModel.IComponent get_Component()
  - [PropertyAccessor] System.ComponentModel.Design.DesignerVerbCollection get_Verbs()
  - [Method] System.Void DoDefaultAction()
  - [Method] System.Void Initialize(System.ComponentModel.IComponent component)

interface System.ComponentModel.Design.IDesignerHost  [System.dll | kept 2/28, stripped 26]
  - [PropertyAccessor] System.ComponentModel.IContainer get_Container()
  - [PropertyAccessor] System.Boolean get_InTransaction()
  - [PropertyAccessor] System.Boolean get_Loading()
  - [PropertyAccessor] System.String get_RootComponentClassName()
  - [PropertyAccessor] System.String get_TransactionDescription()
  - [EventAccessor] System.Void add_Activated(System.EventHandler value)
  - [EventAccessor] System.Void remove_Activated(System.EventHandler value)
  - [EventAccessor] System.Void add_Deactivated(System.EventHandler value)
  - [EventAccessor] System.Void remove_Deactivated(System.EventHandler value)
  - [EventAccessor] System.Void add_LoadComplete(System.EventHandler value)
  - [EventAccessor] System.Void remove_LoadComplete(System.EventHandler value)
  - [EventAccessor] System.Void add_TransactionClosed(System.ComponentModel.Design.DesignerTransactionCloseEventHandler value)
  - [EventAccessor] System.Void remove_TransactionClosed(System.ComponentModel.Design.DesignerTransactionCloseEventHandler value)
  - [EventAccessor] System.Void add_TransactionClosing(System.ComponentModel.Design.DesignerTransactionCloseEventHandler value)
  - [EventAccessor] System.Void remove_TransactionClosing(System.ComponentModel.Design.DesignerTransactionCloseEventHandler value)
  - [EventAccessor] System.Void add_TransactionOpened(System.EventHandler value)
  - [EventAccessor] System.Void remove_TransactionOpened(System.EventHandler value)
  - [EventAccessor] System.Void add_TransactionOpening(System.EventHandler value)
  - [EventAccessor] System.Void remove_TransactionOpening(System.EventHandler value)
  - [Method] System.Void Activate()
  - [Method] System.ComponentModel.IComponent CreateComponent(System.Type componentClass)
  - [Method] System.ComponentModel.IComponent CreateComponent(System.Type componentClass, System.String name)
  - [Method] System.ComponentModel.Design.DesignerTransaction CreateTransaction()
  - [Method] System.ComponentModel.Design.DesignerTransaction CreateTransaction(System.String description)
  - [Method] System.Void DestroyComponent(System.ComponentModel.IComponent component)
  - [Method] System.Type GetType(System.String typeName)

interface System.ComponentModel.Design.IDictionaryService  [System.dll | kept 2/3, stripped 1]
  - [Method] System.Object GetKey(System.Object value)

interface System.ComponentModel.Design.IReferenceService  [System.dll | kept 3/5, stripped 2]
  - [Method] System.ComponentModel.IComponent GetComponent(System.Object reference)
  - [Method] System.Object[] GetReferences()

```

### `System.ComponentModel.Design.Serialization`（2 个类型）

```text
class System.ComponentModel.Design.Serialization.InstanceDescriptor  [System.dll | kept 5/6, stripped 1]
  - [PropertyAccessor] System.Boolean get_IsComplete()

class System.ComponentModel.Design.Serialization.RootDesignerSerializerAttribute  [System.dll | kept 3/7, stripped 4]
  - [Ctor] .ctor(System.String serializerTypeName, System.Type baseSerializerType, System.Boolean reloadable)
  - [Ctor] .ctor(System.Type serializerType, System.Type baseSerializerType, System.Boolean reloadable)
  - [PropertyAccessor] System.Boolean get_Reloadable()
  - [PropertyAccessor] System.String get_SerializerTypeName()

```

### `System.Data`（41 个类型）

```text
class System.Data.Constraint  [System.Data.dll | kept 8/9, stripped 1]
  - [Method] System.Void SetDataSet(System.Data.DataSet dataSet)

class System.Data.ConstraintCollection  [System.Data.dll | kept 8/20, stripped 12]
  - [EventAccessor] System.Void add_CollectionChanged(System.ComponentModel.CollectionChangeEventHandler value)
  - [EventAccessor] System.Void remove_CollectionChanged(System.ComponentModel.CollectionChangeEventHandler value)
  - [Method] System.Data.Constraint Add(System.String name, System.Data.DataColumn column, System.Boolean primaryKey)
  - [Method] System.Data.Constraint Add(System.String name, System.Data.DataColumn primaryKeyColumn, System.Data.DataColumn foreignKeyColumn)
  - [Method] System.Data.Constraint Add(System.String name, System.Data.DataColumn[] primaryKeyColumns, System.Data.DataColumn[] foreignKeyColumns)
  - [Method] System.Void AddRange(System.Data.Constraint[] constraints)
  - [Method] System.Boolean CanRemove(System.Data.Constraint constraint)
  - [Method] System.Void CopyTo(System.Data.Constraint[] array, System.Int32 index)
  - [Method] System.Int32 IndexOf(System.Data.Constraint constraint)
  - [Method] System.Int32 IndexOf(System.String constraintName)
  - [Method] System.Void Remove(System.String name)
  - [Method] System.Void RemoveAt(System.Int32 index)

class System.Data.ConstraintException  [System.Data.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.Data.DataColumn  [System.Data.dll | kept 43/46, stripped 3]
  - [Ctor] .ctor(System.String columnName)
  - [Ctor] .ctor(System.String columnName, System.Type dataType, System.String expr)
  - [Method] System.Void SetOrdinal(System.Int32 ordinal)

class System.Data.DataColumnChangeEventArgs  [System.Data.dll | kept 3/5, stripped 2]
  - [PropertyAccessor] System.Data.DataColumn get_Column()
  - [PropertyAccessor] System.Data.DataRow get_Row()

delegate System.Data.DataColumnChangeEventHandler  [System.Data.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object sender, System.Data.DataColumnChangeEventArgs e, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.Data.DataColumnCollection  [System.Data.dll | kept 10/20, stripped 10]
  - [Method] System.Data.DataColumn Add()
  - [Method] System.Data.DataColumn Add(System.String columnName)
  - [Method] System.Data.DataColumn Add(System.String columnName, System.Type type)
  - [Method] System.Data.DataColumn Add(System.String columnName, System.Type type, System.String expression)
  - [Method] System.Void AddRange(System.Data.DataColumn[] columns)
  - [Method] System.Boolean CanRemove(System.Data.DataColumn column)
  - [Method] System.Void CopyTo(System.Data.DataColumn[] array, System.Int32 index)
  - [Method] System.Int32 IndexOf(System.Data.DataColumn column)
  - [Method] System.Void Remove(System.String name)
  - [Method] System.Void RemoveAt(System.Int32 index)

class System.Data.DataRelation  [System.Data.dll | kept 20/22, stripped 2]
  - [Ctor] .ctor(System.String relationName, System.Data.DataColumn parentColumn, System.Data.DataColumn childColumn)
  - [PropertyAccessor] System.Void set_RelationName(System.String value)

class System.Data.DataRelationCollection  [System.Data.dll | kept 15/27, stripped 12]
  - [Method] System.Data.DataRelation Add(System.Data.DataColumn parentColumn, System.Data.DataColumn childColumn)
  - [Method] System.Data.DataRelation Add(System.Data.DataColumn[] parentColumns, System.Data.DataColumn[] childColumns)
  - [Method] System.Data.DataRelation Add(System.String name, System.Data.DataColumn parentColumn, System.Data.DataColumn childColumn)
  - [Method] System.Data.DataRelation Add(System.String name, System.Data.DataColumn parentColumn, System.Data.DataColumn childColumn, System.Boolean createConstraints)
  - [Method] System.Data.DataRelation Add(System.String name, System.Data.DataColumn[] parentColumns, System.Data.DataColumn[] childColumns)
  - [Method] System.Data.DataRelation Add(System.String name, System.Data.DataColumn[] parentColumns, System.Data.DataColumn[] childColumns, System.Boolean createConstraints)
  - [Method] System.Void AddRange(System.Data.DataRelation[] relations)
  - [Method] System.Boolean CanRemove(System.Data.DataRelation relation)
  - [Method] System.Void CopyTo(System.Data.DataRelation[] array, System.Int32 index)
  - [Method] System.Int32 IndexOf(System.Data.DataRelation relation)
  - [Method] System.Int32 IndexOf(System.String relationName)
  - [Method] System.Void Remove(System.String name)

class System.Data.DataRow  [System.Data.dll | kept 29/53, stripped 24]
  - [PropertyAccessor] System.Object get_Item(System.Int32 columnIndex)
  - [PropertyAccessor] System.Void set_Item(System.Int32 columnIndex, System.Object value)
  - [PropertyAccessor] System.Object get_Item(System.Int32 columnIndex, System.Data.DataRowVersion version)
  - [PropertyAccessor] System.Object get_Item(System.String columnName)
  - [PropertyAccessor] System.Object get_Item(System.String columnName, System.Data.DataRowVersion version)
  - [PropertyAccessor] System.Object[] get_ItemArray()
  - [Method] System.Data.DataRow[] GetChildRows(System.String relationName)
  - [Method] System.Data.DataRow[] GetChildRows(System.String relationName, System.Data.DataRowVersion version)
  - [Method] System.String GetColumnError(System.Int32 columnIndex)
  - [Method] System.String GetColumnError(System.String columnName)
  - [Method] System.Data.DataRow GetParentRow(System.String relationName)
  - [Method] System.Data.DataRow GetParentRow(System.String relationName, System.Data.DataRowVersion version)
  - [Method] System.Data.DataRow[] GetParentRows(System.String relationName)
  - [Method] System.Data.DataRow[] GetParentRows(System.String relationName, System.Data.DataRowVersion version)
  - [Method] System.Boolean IsNull(System.Data.DataColumn column)
  - [Method] System.Boolean IsNull(System.Data.DataColumn column, System.Data.DataRowVersion version)
  - [Method] System.Boolean IsNull(System.Int32 columnIndex)
  - [Method] System.Boolean IsNull(System.String columnName)
  - [Method] System.Void SetAdded()
  - [Method] System.Void SetColumnError(System.String columnName, System.String error)
  - [Method] System.Void SetModified()
  - [Method] System.Void SetNull(System.Data.DataColumn column)
  - [Method] System.Void SetParentRow(System.Data.DataRow parentRow)
  - [Method] System.Void SetParentRow(System.Data.DataRow parentRow, System.Data.DataRelation relation)

class System.Data.DataRowChangeEventArgs  [System.Data.dll | kept 1/3, stripped 2]
  - [PropertyAccessor] System.Data.DataRowAction get_Action()
  - [PropertyAccessor] System.Data.DataRow get_Row()

delegate System.Data.DataRowChangeEventHandler  [System.Data.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object sender, System.Data.DataRowChangeEventArgs e, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.Data.DataRowCollection  [System.Data.dll | kept 7/16, stripped 9]
  - [Method] System.Data.DataRow Add(System.Object[] values)
  - [Method] System.Void Clear()
  - [Method] System.Boolean Contains(System.Object key)
  - [Method] System.Boolean Contains(System.Object[] keys)
  - [Method] System.Data.DataRow Find(System.Object key)
  - [Method] System.Data.DataRow Find(System.Object[] keys)
  - [Method] System.Void InsertAt(System.Data.DataRow row, System.Int32 pos)
  - [Method] System.Void Remove(System.Data.DataRow row)
  - [Method] System.Void RemoveAt(System.Int32 index)

class System.Data.DataRowView  [System.Data.dll | kept 10/21, stripped 11]
  - [PropertyAccessor] System.Boolean get_IsEdit()
  - [PropertyAccessor] System.Object get_Item(System.Int32 ndx)
  - [PropertyAccessor] System.Void set_Item(System.Int32 ndx, System.Object value)
  - [PropertyAccessor] System.Object get_Item(System.String property)
  - [PropertyAccessor] System.Void set_Item(System.String property, System.Object value)
  - [PropertyAccessor] System.Data.DataRowVersion get_RowVersion()
  - [Method] System.Void BeginEdit()
  - [Method] System.Void CancelEdit()
  - [Method] System.Data.DataView CreateChildView(System.String relationName)
  - [Method] System.Data.DataView CreateChildView(System.String relationName, System.Boolean followParent)
  - [Method] System.Void Delete()

class System.Data.DataSet  [System.Data.dll | kept 40/105, stripped 65]
  - [PropertyAccessor] System.Data.DataViewManager get_DefaultViewManager()
  - [PropertyAccessor] System.Boolean get_HasErrors()
  - [PropertyAccessor] System.Boolean get_IsInitialized()
  - [PropertyAccessor] System.Void set_SchemaSerializationMode(System.Data.SchemaSerializationMode value)
  - [PropertyAccessor] System.Void set_Site(System.ComponentModel.ISite value)
  - [EventAccessor] System.Void add_Initialized(System.EventHandler value)
  - [EventAccessor] System.Void remove_Initialized(System.EventHandler value)
  - [EventAccessor] System.Void add_MergeFailed(System.Data.MergeFailedEventHandler value)
  - [EventAccessor] System.Void remove_MergeFailed(System.Data.MergeFailedEventHandler value)
  - [Method] System.Void AcceptChanges()
  - [Method] System.Void BeginInit()
  - [Method] System.Data.DataSet Copy()
  - [Method] System.Data.DataTableReader CreateDataReader()
  - [Method] System.Data.DataTableReader CreateDataReader(System.Data.DataTable[] dataTables)
  - [Method] System.Data.SchemaSerializationMode DetermineSchemaSerializationMode(System.Runtime.Serialization.SerializationInfo info, System.Runtime.Serialization.StreamingContext context)
  - [Method] System.Data.SchemaSerializationMode DetermineSchemaSerializationMode(System.Xml.XmlReader reader)
  - [Method] System.Void EndInit()
  - [Method] System.Data.DataSet GetChanges()
  - [Method] System.Data.DataSet GetChanges(System.Data.DataRowState rowStates)
  - [Method] System.Xml.Schema.XmlSchema GetSchemaSerializable()
  - [Method] System.Void GetSerializationData(System.Runtime.Serialization.SerializationInfo info, System.Runtime.Serialization.StreamingContext context)
  - [Method] System.String GetXml()
  - [Method] System.String GetXmlSchema()
  - [Method] System.Boolean HasChanges()
  - [Method] System.Boolean HasChanges(System.Data.DataRowState rowStates)
  - [Method] System.Void InferXmlSchema(System.IO.Stream stream, System.String[] nsArray)
  - [Method] System.Void InferXmlSchema(System.IO.TextReader reader, System.String[] nsArray)
  - [Method] System.Void InferXmlSchema(System.String fileName, System.String[] nsArray)
  - [Method] System.Void InferXmlSchema(System.Xml.XmlReader reader, System.String[] nsArray)
  - [Method] System.Boolean IsBinarySerialized(System.Runtime.Serialization.SerializationInfo info, System.Runtime.Serialization.StreamingContext context)
  - [Method] System.Void Load(System.Data.IDataReader reader, System.Data.LoadOption loadOption, System.Data.DataTable[] tables)
  - [Method] System.Void Load(System.Data.IDataReader reader, System.Data.LoadOption loadOption, System.Data.FillErrorEventHandler errorHandler, System.Data.DataTable[] tables)
  - [Method] System.Void Load(System.Data.IDataReader reader, System.Data.LoadOption loadOption, System.String[] tables)
  - [Method] System.Void Merge(System.Data.DataRow[] rows)
  - [Method] System.Void Merge(System.Data.DataRow[] rows, System.Boolean preserveChanges, System.Data.MissingSchemaAction missingSchemaAction)
  - [Method] System.Void Merge(System.Data.DataSet dataSet, System.Boolean preserveChanges)
  - [Method] System.Void Merge(System.Data.DataTable table)
  - [Method] System.Void Merge(System.Data.DataTable table, System.Boolean preserveChanges, System.Data.MissingSchemaAction missingSchemaAction)
  - [Method] System.Data.XmlReadMode ReadXml(System.IO.Stream stream)
  - [Method] System.Data.XmlReadMode ReadXml(System.IO.Stream stream, System.Data.XmlReadMode mode)
  - [Method] System.Data.XmlReadMode ReadXml(System.IO.TextReader reader)
  - [Method] System.Data.XmlReadMode ReadXml(System.IO.TextReader reader, System.Data.XmlReadMode mode)
  - [Method] System.Data.XmlReadMode ReadXml(System.String fileName)
  - [Method] System.Data.XmlReadMode ReadXml(System.String fileName, System.Data.XmlReadMode mode)
  - [Method] System.Void ReadXmlSchema(System.IO.Stream stream)
  - [Method] System.Void ReadXmlSchema(System.IO.TextReader reader)
  - [Method] System.Void ReadXmlSchema(System.String fileName)
  - [Method] System.Void RejectChanges()
  - [Method] System.Boolean ShouldSerializeRelations()
  - [Method] System.Boolean ShouldSerializeTables()
  - [Method] System.Void WriteXml(System.IO.Stream stream)
  - [Method] System.Void WriteXml(System.IO.Stream stream, System.Data.XmlWriteMode mode)
  - [Method] System.Void WriteXml(System.IO.TextWriter writer)
  - [Method] System.Void WriteXml(System.IO.TextWriter writer, System.Data.XmlWriteMode mode)
  - [Method] System.Void WriteXml(System.String fileName)
  - [Method] System.Void WriteXml(System.String fileName, System.Data.XmlWriteMode mode)
  - [Method] System.Void WriteXml(System.Xml.XmlWriter writer)
  - [Method] System.Void WriteXmlSchema(System.IO.Stream stream)
  - [Method] System.Void WriteXmlSchema(System.IO.Stream stream, System.Converter`2<System.Type,System.String> multipleTargetConverter)
  - [Method] System.Void WriteXmlSchema(System.IO.TextWriter writer)
  - [Method] System.Void WriteXmlSchema(System.IO.TextWriter writer, System.Converter`2<System.Type,System.String> multipleTargetConverter)
  - [Method] System.Void WriteXmlSchema(System.String fileName)
  - [Method] System.Void WriteXmlSchema(System.String fileName, System.Converter`2<System.Type,System.String> multipleTargetConverter)
  - [Method] System.Void WriteXmlSchema(System.Xml.XmlWriter writer)
  - [Method] System.Void WriteXmlSchema(System.Xml.XmlWriter writer, System.Converter`2<System.Type,System.String> multipleTargetConverter)

class System.Data.DataTable  [System.Data.dll | kept 56/136, stripped 80]
  - [Ctor] .ctor(System.String tableName, System.String tableNamespace)
  - [PropertyAccessor] System.Data.DataView get_DefaultView()
  - [PropertyAccessor] System.String get_DisplayExpression()
  - [PropertyAccessor] System.Void set_DisplayExpression(System.String value)
  - [PropertyAccessor] System.Boolean get_HasErrors()
  - [PropertyAccessor] System.Boolean get_IsInitialized()
  - [PropertyAccessor] System.Void set_Site(System.ComponentModel.ISite value)
  - [EventAccessor] System.Void add_ColumnChanged(System.Data.DataColumnChangeEventHandler value)
  - [EventAccessor] System.Void remove_ColumnChanged(System.Data.DataColumnChangeEventHandler value)
  - [EventAccessor] System.Void add_ColumnChanging(System.Data.DataColumnChangeEventHandler value)
  - [EventAccessor] System.Void remove_ColumnChanging(System.Data.DataColumnChangeEventHandler value)
  - [EventAccessor] System.Void add_Initialized(System.EventHandler value)
  - [EventAccessor] System.Void remove_Initialized(System.EventHandler value)
  - [EventAccessor] System.Void add_RowChanged(System.Data.DataRowChangeEventHandler value)
  - [EventAccessor] System.Void remove_RowChanged(System.Data.DataRowChangeEventHandler value)
  - [EventAccessor] System.Void add_RowChanging(System.Data.DataRowChangeEventHandler value)
  - [EventAccessor] System.Void remove_RowChanging(System.Data.DataRowChangeEventHandler value)
  - [EventAccessor] System.Void add_RowDeleted(System.Data.DataRowChangeEventHandler value)
  - [EventAccessor] System.Void remove_RowDeleted(System.Data.DataRowChangeEventHandler value)
  - [EventAccessor] System.Void add_RowDeleting(System.Data.DataRowChangeEventHandler value)
  - [EventAccessor] System.Void remove_RowDeleting(System.Data.DataRowChangeEventHandler value)
  - [EventAccessor] System.Void add_TableCleared(System.Data.DataTableClearEventHandler value)
  - [EventAccessor] System.Void remove_TableCleared(System.Data.DataTableClearEventHandler value)
  - [EventAccessor] System.Void add_TableClearing(System.Data.DataTableClearEventHandler value)
  - [EventAccessor] System.Void remove_TableClearing(System.Data.DataTableClearEventHandler value)
  - [EventAccessor] System.Void add_TableNewRow(System.Data.DataTableNewRowEventHandler value)
  - [EventAccessor] System.Void remove_TableNewRow(System.Data.DataTableNewRowEventHandler value)
  - [Method] System.Void AcceptChanges()
  - [Method] System.Void BeginInit()
  - [Method] System.Void BeginLoadData()
  - [Method] System.Object Compute(System.String expression, System.String filter)
  - [Method] System.Data.DataTable Copy()
  - [Method] System.Data.DataTableReader CreateDataReader()
  - [Method] System.Void EndInit()
  - [Method] System.Void EndLoadData()
  - [Method] System.Data.DataTable GetChanges()
  - [Method] System.Data.DataTable GetChanges(System.Data.DataRowState rowStates)
  - [Method] System.Data.DataRow[] GetErrors()
  - [Method] System.Void ImportRow(System.Data.DataRow row)
  - [Method] System.Void Load(System.Data.IDataReader reader)
  - [Method] System.Void Load(System.Data.IDataReader reader, System.Data.LoadOption loadOption)
  - [Method] System.Void Load(System.Data.IDataReader reader, System.Data.LoadOption loadOption, System.Data.FillErrorEventHandler errorHandler)
  - [Method] System.Data.DataRow LoadDataRow(System.Object[] values, System.Boolean fAcceptChanges)
  - [Method] System.Data.DataRow LoadDataRow(System.Object[] values, System.Data.LoadOption loadOption)
  - [Method] System.Void Merge(System.Data.DataTable table, System.Boolean preserveChanges)
  - [Method] System.Data.XmlReadMode ReadXml(System.IO.Stream stream)
  - [Method] System.Data.XmlReadMode ReadXml(System.IO.TextReader reader)
  - [Method] System.Data.XmlReadMode ReadXml(System.String fileName)
  - [Method] System.Data.XmlReadMode ReadXml(System.Xml.XmlReader reader)
  - [Method] System.Void ReadXmlSchema(System.IO.Stream stream)
  - [Method] System.Void ReadXmlSchema(System.IO.TextReader reader)
  - [Method] System.Void ReadXmlSchema(System.String fileName)
  - [Method] System.Void ReadXmlSchema(System.Xml.XmlReader reader)
  - [Method] System.Void RejectChanges()
  - [Method] System.Data.DataRow[] Select()
  - [Method] System.Data.DataRow[] Select(System.String filterExpression)
  - [Method] System.Data.DataRow[] Select(System.String filterExpression, System.String sort)
  - [Method] System.Data.DataRow[] Select(System.String filterExpression, System.String sort, System.Data.DataViewRowState recordStates)
  - [Method] System.Void WriteXml(System.IO.Stream stream)
  - [Method] System.Void WriteXml(System.IO.Stream stream, System.Boolean writeHierarchy)
  - [Method] System.Void WriteXml(System.IO.Stream stream, System.Data.XmlWriteMode mode)
  - [Method] System.Void WriteXml(System.IO.Stream stream, System.Data.XmlWriteMode mode, System.Boolean writeHierarchy)
  - [Method] System.Void WriteXml(System.IO.TextWriter writer)
  - [Method] System.Void WriteXml(System.IO.TextWriter writer, System.Boolean writeHierarchy)
  - [Method] System.Void WriteXml(System.IO.TextWriter writer, System.Data.XmlWriteMode mode)
  - [Method] System.Void WriteXml(System.IO.TextWriter writer, System.Data.XmlWriteMode mode, System.Boolean writeHierarchy)
  - [Method] System.Void WriteXml(System.String fileName)
  - [Method] System.Void WriteXml(System.String fileName, System.Boolean writeHierarchy)
  - [Method] System.Void WriteXml(System.String fileName, System.Data.XmlWriteMode mode)
  - [Method] System.Void WriteXml(System.String fileName, System.Data.XmlWriteMode mode, System.Boolean writeHierarchy)
  - [Method] System.Void WriteXml(System.Xml.XmlWriter writer)
  - [Method] System.Void WriteXml(System.Xml.XmlWriter writer, System.Boolean writeHierarchy)
  - [Method] System.Void WriteXml(System.Xml.XmlWriter writer, System.Data.XmlWriteMode mode)
  - [Method] System.Void WriteXmlSchema(System.IO.Stream stream)
  - [Method] System.Void WriteXmlSchema(System.IO.Stream stream, System.Boolean writeHierarchy)
  - [Method] System.Void WriteXmlSchema(System.IO.TextWriter writer)
  - [Method] System.Void WriteXmlSchema(System.IO.TextWriter writer, System.Boolean writeHierarchy)
  - [Method] System.Void WriteXmlSchema(System.String fileName)
  - [Method] System.Void WriteXmlSchema(System.String fileName, System.Boolean writeHierarchy)
  - [Method] System.Void WriteXmlSchema(System.Xml.XmlWriter writer)

class System.Data.DataTableClearEventArgs  [System.Data.dll | kept 1/4, stripped 3]
  - [PropertyAccessor] System.Data.DataTable get_Table()
  - [PropertyAccessor] System.String get_TableName()
  - [PropertyAccessor] System.String get_TableNamespace()

delegate System.Data.DataTableClearEventHandler  [System.Data.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object sender, System.Data.DataTableClearEventArgs e, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.Data.DataTableCollection  [System.Data.dll | kept 10/25, stripped 15]
  - [EventAccessor] System.Void add_CollectionChanged(System.ComponentModel.CollectionChangeEventHandler value)
  - [EventAccessor] System.Void remove_CollectionChanged(System.ComponentModel.CollectionChangeEventHandler value)
  - [EventAccessor] System.Void add_CollectionChanging(System.ComponentModel.CollectionChangeEventHandler value)
  - [EventAccessor] System.Void remove_CollectionChanging(System.ComponentModel.CollectionChangeEventHandler value)
  - [Method] System.Data.DataTable Add()
  - [Method] System.Data.DataTable Add(System.String name)
  - [Method] System.Data.DataTable Add(System.String name, System.String tableNamespace)
  - [Method] System.Void AddRange(System.Data.DataTable[] tables)
  - [Method] System.Boolean CanRemove(System.Data.DataTable table)
  - [Method] System.Boolean Contains(System.String name, System.String tableNamespace)
  - [Method] System.Void CopyTo(System.Data.DataTable[] array, System.Int32 index)
  - [Method] System.Int32 IndexOf(System.String tableName, System.String tableNamespace)
  - [Method] System.Void Remove(System.String name)
  - [Method] System.Void Remove(System.String name, System.String tableNamespace)
  - [Method] System.Void RemoveAt(System.Int32 index)

class System.Data.DataTableNewRowEventArgs  [System.Data.dll | kept 1/2, stripped 1]
  - [PropertyAccessor] System.Data.DataRow get_Row()

delegate System.Data.DataTableNewRowEventHandler  [System.Data.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object sender, System.Data.DataTableNewRowEventArgs e, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.Data.DataView  [System.Data.dll | kept 21/52, stripped 31]
  - [Ctor] .ctor()
  - [Ctor] .ctor(System.Data.DataTable table)
  - [Ctor] .ctor(System.Data.DataTable table, System.String RowFilter, System.String Sort, System.Data.DataViewRowState RowState)
  - [PropertyAccessor] System.Void set_AllowDelete(System.Boolean value)
  - [PropertyAccessor] System.Boolean get_AllowEdit()
  - [PropertyAccessor] System.Void set_AllowEdit(System.Boolean value)
  - [PropertyAccessor] System.Void set_AllowNew(System.Boolean value)
  - [PropertyAccessor] System.Boolean get_ApplyDefaultSort()
  - [PropertyAccessor] System.Void set_ApplyDefaultSort(System.Boolean value)
  - [PropertyAccessor] System.Boolean get_IsInitialized()
  - [PropertyAccessor] System.String get_RowFilter()
  - [PropertyAccessor] System.Void set_RowFilter(System.String value)
  - [PropertyAccessor] System.Void set_RowStateFilter(System.Data.DataViewRowState value)
  - [PropertyAccessor] System.Void set_Sort(System.String value)
  - [PropertyAccessor] System.Void set_Table(System.Data.DataTable value)
  - [EventAccessor] System.Void add_Initialized(System.EventHandler value)
  - [EventAccessor] System.Void remove_Initialized(System.EventHandler value)
  - [EventAccessor] System.Void add_ListChanged(System.ComponentModel.ListChangedEventHandler value)
  - [EventAccessor] System.Void remove_ListChanged(System.ComponentModel.ListChangedEventHandler value)
  - [Method] System.Void BeginInit()
  - [Method] System.Void EndInit()
  - [Method] System.Boolean Equals(System.Data.DataView view)
  - [Method] System.Int32 Find(System.Object key)
  - [Method] System.Int32 Find(System.Object[] key)
  - [Method] System.Data.DataRowView[] FindRows(System.Object key)
  - [Method] System.Data.DataRowView[] FindRows(System.Object[] key)
  - [Method] System.Void Open()
  - [Method] System.Data.DataTable ToTable()
  - [Method] System.Data.DataTable ToTable(System.Boolean distinct, System.String[] columnNames)
  - [Method] System.Data.DataTable ToTable(System.String tableName)
  - [Method] System.Data.DataTable ToTable(System.String tableName, System.Boolean distinct, System.String[] columnNames)

class System.Data.DataViewManager  [System.Data.dll | kept 1/13, stripped 12]
  - [Ctor] .ctor()
  - [Ctor] .ctor(System.Data.DataSet dataSet)
  - [PropertyAccessor] System.Data.DataSet get_DataSet()
  - [PropertyAccessor] System.Void set_DataSet(System.Data.DataSet value)
  - [PropertyAccessor] System.String get_DataViewSettingCollectionString()
  - [PropertyAccessor] System.Void set_DataViewSettingCollectionString(System.String value)
  - [EventAccessor] System.Void add_ListChanged(System.ComponentModel.ListChangedEventHandler value)
  - [EventAccessor] System.Void remove_ListChanged(System.ComponentModel.ListChangedEventHandler value)
  - [Method] System.Data.DataView CreateDataView(System.Data.DataTable table)
  - [Method] System.Void OnListChanged(System.ComponentModel.ListChangedEventArgs e)
  - [Method] System.Void RelationCollectionChanged(System.Object sender, System.ComponentModel.CollectionChangeEventArgs e)
  - [Method] System.Void TableCollectionChanged(System.Object sender, System.ComponentModel.CollectionChangeEventArgs e)

class System.Data.DataViewSetting  [System.Data.dll | kept 4/10, stripped 6]
  - [PropertyAccessor] System.Void set_ApplyDefaultSort(System.Boolean value)
  - [PropertyAccessor] System.Data.DataViewManager get_DataViewManager()
  - [PropertyAccessor] System.Void set_RowFilter(System.String value)
  - [PropertyAccessor] System.Void set_RowStateFilter(System.Data.DataViewRowState value)
  - [PropertyAccessor] System.Void set_Sort(System.String value)
  - [PropertyAccessor] System.Data.DataTable get_Table()

class System.Data.DataViewSettingCollection  [System.Data.dll | kept 2/12, stripped 10]
  - [PropertyAccessor] System.Int32 get_Count()
  - [PropertyAccessor] System.Boolean get_IsReadOnly()
  - [PropertyAccessor] System.Boolean get_IsSynchronized()
  - [PropertyAccessor] System.Data.DataViewSetting get_Item(System.Int32 index)
  - [PropertyAccessor] System.Void set_Item(System.Int32 index, System.Data.DataViewSetting value)
  - [PropertyAccessor] System.Data.DataViewSetting get_Item(System.String tableName)
  - [PropertyAccessor] System.Object get_SyncRoot()
  - [Method] System.Void CopyTo(System.Array ar, System.Int32 index)
  - [Method] System.Void CopyTo(System.Data.DataViewSetting[] ar, System.Int32 index)
  - [Method] System.Collections.IEnumerator GetEnumerator()

class System.Data.DeletedRowInaccessibleException  [System.Data.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.Data.DuplicateNameException  [System.Data.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.Data.EvaluateException  [System.Data.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.Data.ForeignKeyConstraint  [System.Data.dll | kept 15/18, stripped 3]
  - [Ctor] .ctor(System.Data.DataColumn parentColumn, System.Data.DataColumn childColumn)
  - [Ctor] .ctor(System.String constraintName, System.Data.DataColumn parentColumn, System.Data.DataColumn childColumn)
  - [Ctor] .ctor(System.String constraintName, System.String parentTableName, System.String parentTableNamespace, System.String[] parentColumnNames, System.String[] childColumnNames, System.Data.AcceptRejectRule acceptRejectRule, System.Data.Rule deleteRule, System.Data.Rule updateRule)

class System.Data.InRowChangingEventException  [System.Data.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.Data.InternalDataCollectionBase  [System.Data.dll | kept 7/8, stripped 1]
  - [PropertyAccessor] System.Boolean get_IsReadOnly()

class System.Data.InvalidConstraintException  [System.Data.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.Data.InvalidExpressionException  [System.Data.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.Data.MergeFailedEventArgs  [System.Data.dll | kept 2/3, stripped 1]
  - [PropertyAccessor] System.Data.DataTable get_Table()

delegate System.Data.MergeFailedEventHandler  [System.Data.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object sender, System.Data.MergeFailedEventArgs e, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.Data.NoNullAllowedException  [System.Data.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.Data.ReadOnlyException  [System.Data.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.Data.RowNotInTableException  [System.Data.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.Data.SyntaxErrorException  [System.Data.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.Data.UniqueConstraint  [System.Data.dll | kept 10/14, stripped 4]
  - [Ctor] .ctor(System.Data.DataColumn column, System.Boolean isPrimaryKey)
  - [Ctor] .ctor(System.Data.DataColumn[] columns, System.Boolean isPrimaryKey)
  - [Ctor] .ctor(System.String name, System.Data.DataColumn column)
  - [Ctor] .ctor(System.String name, System.Data.DataColumn column, System.Boolean isPrimaryKey)

class System.Data.VersionNotFoundException  [System.Data.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

```

### `System.Data.SqlTypes`（16 个类型）

```text
struct System.Data.SqlTypes.SqlBinary  [System.Data.dll | kept 14/31, stripped 17]
  - [PropertyAccessor] System.Byte get_Item(System.Int32 index)
  - [PropertyAccessor] System.Int32 get_Length()
  - [Method] static System.Data.SqlTypes.SqlBinary Add(System.Data.SqlTypes.SqlBinary x, System.Data.SqlTypes.SqlBinary y)
  - [Method] static System.Data.SqlTypes.SqlBinary Concat(System.Data.SqlTypes.SqlBinary x, System.Data.SqlTypes.SqlBinary y)
  - [Method] static System.Data.SqlTypes.SqlBoolean Equals(System.Data.SqlTypes.SqlBinary x, System.Data.SqlTypes.SqlBinary y)
  - [Method] static System.Data.SqlTypes.SqlBoolean GreaterThan(System.Data.SqlTypes.SqlBinary x, System.Data.SqlTypes.SqlBinary y)
  - [Method] static System.Data.SqlTypes.SqlBoolean GreaterThanOrEqual(System.Data.SqlTypes.SqlBinary x, System.Data.SqlTypes.SqlBinary y)
  - [Method] static System.Data.SqlTypes.SqlBoolean LessThan(System.Data.SqlTypes.SqlBinary x, System.Data.SqlTypes.SqlBinary y)
  - [Method] static System.Data.SqlTypes.SqlBoolean LessThanOrEqual(System.Data.SqlTypes.SqlBinary x, System.Data.SqlTypes.SqlBinary y)
  - [Method] static System.Data.SqlTypes.SqlBoolean NotEquals(System.Data.SqlTypes.SqlBinary x, System.Data.SqlTypes.SqlBinary y)
  - [Method] static System.Data.SqlTypes.SqlBinary op_Addition(System.Data.SqlTypes.SqlBinary x, System.Data.SqlTypes.SqlBinary y)
  - [Method] static System.Byte[] op_Explicit(System.Data.SqlTypes.SqlBinary x)
  - [Method] static System.Data.SqlTypes.SqlBinary op_Explicit(System.Data.SqlTypes.SqlGuid x)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_GreaterThanOrEqual(System.Data.SqlTypes.SqlBinary x, System.Data.SqlTypes.SqlBinary y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_Inequality(System.Data.SqlTypes.SqlBinary x, System.Data.SqlTypes.SqlBinary y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_LessThanOrEqual(System.Data.SqlTypes.SqlBinary x, System.Data.SqlTypes.SqlBinary y)
  - [Method] System.Data.SqlTypes.SqlGuid ToSqlGuid()

struct System.Data.SqlTypes.SqlBoolean  [System.Data.dll | kept 25/62, stripped 37]
  - [Method] static System.Data.SqlTypes.SqlBoolean Equals(System.Data.SqlTypes.SqlBoolean x, System.Data.SqlTypes.SqlBoolean y)
  - [Method] static System.Data.SqlTypes.SqlBoolean GreaterThan(System.Data.SqlTypes.SqlBoolean x, System.Data.SqlTypes.SqlBoolean y)
  - [Method] static System.Data.SqlTypes.SqlBoolean GreaterThanOrEquals(System.Data.SqlTypes.SqlBoolean x, System.Data.SqlTypes.SqlBoolean y)
  - [Method] static System.Data.SqlTypes.SqlBoolean LessThan(System.Data.SqlTypes.SqlBoolean x, System.Data.SqlTypes.SqlBoolean y)
  - [Method] static System.Data.SqlTypes.SqlBoolean LessThanOrEquals(System.Data.SqlTypes.SqlBoolean x, System.Data.SqlTypes.SqlBoolean y)
  - [Method] static System.Data.SqlTypes.SqlBoolean NotEquals(System.Data.SqlTypes.SqlBoolean x, System.Data.SqlTypes.SqlBoolean y)
  - [Method] static System.Data.SqlTypes.SqlBoolean OnesComplement(System.Data.SqlTypes.SqlBoolean x)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_ExclusiveOr(System.Data.SqlTypes.SqlBoolean x, System.Data.SqlTypes.SqlBoolean y)
  - [Method] static System.Boolean op_Explicit(System.Data.SqlTypes.SqlBoolean x)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_Explicit(System.Data.SqlTypes.SqlByte x)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_Explicit(System.Data.SqlTypes.SqlDecimal x)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_Explicit(System.Data.SqlTypes.SqlDouble x)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_Explicit(System.Data.SqlTypes.SqlInt16 x)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_Explicit(System.Data.SqlTypes.SqlInt32 x)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_Explicit(System.Data.SqlTypes.SqlInt64 x)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_Explicit(System.Data.SqlTypes.SqlMoney x)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_Explicit(System.Data.SqlTypes.SqlSingle x)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_Explicit(System.Data.SqlTypes.SqlString x)
  - [Method] static System.Boolean op_False(System.Data.SqlTypes.SqlBoolean x)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_GreaterThan(System.Data.SqlTypes.SqlBoolean x, System.Data.SqlTypes.SqlBoolean y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_GreaterThanOrEqual(System.Data.SqlTypes.SqlBoolean x, System.Data.SqlTypes.SqlBoolean y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_Inequality(System.Data.SqlTypes.SqlBoolean x, System.Data.SqlTypes.SqlBoolean y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_LessThan(System.Data.SqlTypes.SqlBoolean x, System.Data.SqlTypes.SqlBoolean y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_LessThanOrEqual(System.Data.SqlTypes.SqlBoolean x, System.Data.SqlTypes.SqlBoolean y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_LogicalNot(System.Data.SqlTypes.SqlBoolean x)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_OnesComplement(System.Data.SqlTypes.SqlBoolean x)
  - [Method] static System.Data.SqlTypes.SqlBoolean Parse(System.String s)
  - [Method] System.Data.SqlTypes.SqlByte ToSqlByte()
  - [Method] System.Data.SqlTypes.SqlDecimal ToSqlDecimal()
  - [Method] System.Data.SqlTypes.SqlDouble ToSqlDouble()
  - [Method] System.Data.SqlTypes.SqlInt16 ToSqlInt16()
  - [Method] System.Data.SqlTypes.SqlInt32 ToSqlInt32()
  - [Method] System.Data.SqlTypes.SqlInt64 ToSqlInt64()
  - [Method] System.Data.SqlTypes.SqlMoney ToSqlMoney()
  - [Method] System.Data.SqlTypes.SqlSingle ToSqlSingle()
  - [Method] System.Data.SqlTypes.SqlString ToSqlString()
  - [Method] static System.Data.SqlTypes.SqlBoolean Xor(System.Data.SqlTypes.SqlBoolean x, System.Data.SqlTypes.SqlBoolean y)

struct System.Data.SqlTypes.SqlByte  [System.Data.dll | kept 26/65, stripped 39]
  - [Method] static System.Data.SqlTypes.SqlByte Add(System.Data.SqlTypes.SqlByte x, System.Data.SqlTypes.SqlByte y)
  - [Method] static System.Data.SqlTypes.SqlByte BitwiseAnd(System.Data.SqlTypes.SqlByte x, System.Data.SqlTypes.SqlByte y)
  - [Method] static System.Data.SqlTypes.SqlByte BitwiseOr(System.Data.SqlTypes.SqlByte x, System.Data.SqlTypes.SqlByte y)
  - [Method] static System.Data.SqlTypes.SqlByte Divide(System.Data.SqlTypes.SqlByte x, System.Data.SqlTypes.SqlByte y)
  - [Method] static System.Data.SqlTypes.SqlBoolean Equals(System.Data.SqlTypes.SqlByte x, System.Data.SqlTypes.SqlByte y)
  - [Method] static System.Data.SqlTypes.SqlBoolean GreaterThanOrEqual(System.Data.SqlTypes.SqlByte x, System.Data.SqlTypes.SqlByte y)
  - [Method] static System.Data.SqlTypes.SqlBoolean LessThanOrEqual(System.Data.SqlTypes.SqlByte x, System.Data.SqlTypes.SqlByte y)
  - [Method] static System.Data.SqlTypes.SqlByte Mod(System.Data.SqlTypes.SqlByte x, System.Data.SqlTypes.SqlByte y)
  - [Method] static System.Data.SqlTypes.SqlByte Modulus(System.Data.SqlTypes.SqlByte x, System.Data.SqlTypes.SqlByte y)
  - [Method] static System.Data.SqlTypes.SqlByte Multiply(System.Data.SqlTypes.SqlByte x, System.Data.SqlTypes.SqlByte y)
  - [Method] static System.Data.SqlTypes.SqlBoolean NotEquals(System.Data.SqlTypes.SqlByte x, System.Data.SqlTypes.SqlByte y)
  - [Method] static System.Data.SqlTypes.SqlByte OnesComplement(System.Data.SqlTypes.SqlByte x)
  - [Method] static System.Data.SqlTypes.SqlByte op_BitwiseAnd(System.Data.SqlTypes.SqlByte x, System.Data.SqlTypes.SqlByte y)
  - [Method] static System.Data.SqlTypes.SqlByte op_BitwiseOr(System.Data.SqlTypes.SqlByte x, System.Data.SqlTypes.SqlByte y)
  - [Method] static System.Data.SqlTypes.SqlByte op_ExclusiveOr(System.Data.SqlTypes.SqlByte x, System.Data.SqlTypes.SqlByte y)
  - [Method] static System.Data.SqlTypes.SqlByte op_Explicit(System.Data.SqlTypes.SqlBoolean x)
  - [Method] static System.Byte op_Explicit(System.Data.SqlTypes.SqlByte x)
  - [Method] static System.Data.SqlTypes.SqlByte op_Explicit(System.Data.SqlTypes.SqlDecimal x)
  - [Method] static System.Data.SqlTypes.SqlByte op_Explicit(System.Data.SqlTypes.SqlDouble x)
  - [Method] static System.Data.SqlTypes.SqlByte op_Explicit(System.Data.SqlTypes.SqlInt16 x)
  - [Method] static System.Data.SqlTypes.SqlByte op_Explicit(System.Data.SqlTypes.SqlInt32 x)
  - [Method] static System.Data.SqlTypes.SqlByte op_Explicit(System.Data.SqlTypes.SqlMoney x)
  - [Method] static System.Data.SqlTypes.SqlByte op_Explicit(System.Data.SqlTypes.SqlSingle x)
  - [Method] static System.Data.SqlTypes.SqlByte op_Explicit(System.Data.SqlTypes.SqlString x)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_GreaterThanOrEqual(System.Data.SqlTypes.SqlByte x, System.Data.SqlTypes.SqlByte y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_Inequality(System.Data.SqlTypes.SqlByte x, System.Data.SqlTypes.SqlByte y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_LessThanOrEqual(System.Data.SqlTypes.SqlByte x, System.Data.SqlTypes.SqlByte y)
  - [Method] static System.Data.SqlTypes.SqlByte op_Modulus(System.Data.SqlTypes.SqlByte x, System.Data.SqlTypes.SqlByte y)
  - [Method] static System.Data.SqlTypes.SqlByte op_OnesComplement(System.Data.SqlTypes.SqlByte x)
  - [Method] static System.Data.SqlTypes.SqlByte Parse(System.String s)
  - [Method] static System.Data.SqlTypes.SqlByte Subtract(System.Data.SqlTypes.SqlByte x, System.Data.SqlTypes.SqlByte y)
  - [Method] System.Data.SqlTypes.SqlBoolean ToSqlBoolean()
  - [Method] System.Data.SqlTypes.SqlDecimal ToSqlDecimal()
  - [Method] System.Data.SqlTypes.SqlInt16 ToSqlInt16()
  - [Method] System.Data.SqlTypes.SqlInt32 ToSqlInt32()
  - [Method] System.Data.SqlTypes.SqlMoney ToSqlMoney()
  - [Method] System.Data.SqlTypes.SqlSingle ToSqlSingle()
  - [Method] System.Data.SqlTypes.SqlString ToSqlString()
  - [Method] static System.Data.SqlTypes.SqlByte Xor(System.Data.SqlTypes.SqlByte x, System.Data.SqlTypes.SqlByte y)

class System.Data.SqlTypes.SqlBytes  [System.Data.dll | kept 10/23, stripped 13]
  - [Ctor] .ctor(System.IO.Stream s)
  - [PropertyAccessor] System.Byte get_Item(System.Int64 offset)
  - [PropertyAccessor] System.Void set_Item(System.Int64 offset, System.Byte value)
  - [PropertyAccessor] System.Int64 get_MaxLength()
  - [PropertyAccessor] System.Data.SqlTypes.StorageState get_Storage()
  - [PropertyAccessor] System.IO.Stream get_Stream()
  - [PropertyAccessor] System.Void set_Stream(System.IO.Stream value)
  - [Method] static System.Data.SqlTypes.SqlBytes op_Explicit(System.Data.SqlTypes.SqlBinary value)
  - [Method] static System.Data.SqlTypes.SqlBinary op_Explicit(System.Data.SqlTypes.SqlBytes value)
  - [Method] System.Int64 Read(System.Int64 offset, System.Byte[] buffer, System.Int32 offsetInBuffer, System.Int32 count)
  - [Method] System.Void SetLength(System.Int64 value)
  - [Method] System.Data.SqlTypes.SqlBinary ToSqlBinary()
  - [Method] System.Void Write(System.Int64 offset, System.Byte[] buffer, System.Int32 offsetInBuffer, System.Int32 count)

class System.Data.SqlTypes.SqlChars  [System.Data.dll | kept 10/20, stripped 10]
  - [PropertyAccessor] System.Char get_Item(System.Int64 offset)
  - [PropertyAccessor] System.Void set_Item(System.Int64 offset, System.Char value)
  - [PropertyAccessor] System.Int64 get_MaxLength()
  - [PropertyAccessor] System.Data.SqlTypes.StorageState get_Storage()
  - [Method] static System.Data.SqlTypes.SqlString op_Explicit(System.Data.SqlTypes.SqlChars value)
  - [Method] static System.Data.SqlTypes.SqlChars op_Explicit(System.Data.SqlTypes.SqlString value)
  - [Method] System.Int64 Read(System.Int64 offset, System.Char[] buffer, System.Int32 offsetInBuffer, System.Int32 count)
  - [Method] System.Void SetLength(System.Int64 value)
  - [Method] System.Data.SqlTypes.SqlString ToSqlString()
  - [Method] System.Void Write(System.Int64 offset, System.Char[] buffer, System.Int32 offsetInBuffer, System.Int32 count)

struct System.Data.SqlTypes.SqlDateTime  [System.Data.dll | kept 24/43, stripped 19]
  - [Ctor] .ctor(System.Int32 year, System.Int32 month, System.Int32 day)
  - [Ctor] .ctor(System.Int32 year, System.Int32 month, System.Int32 day, System.Int32 hour, System.Int32 minute, System.Int32 second)
  - [Ctor] .ctor(System.Int32 year, System.Int32 month, System.Int32 day, System.Int32 hour, System.Int32 minute, System.Int32 second, System.Double millisecond)
  - [Ctor] .ctor(System.Int32 year, System.Int32 month, System.Int32 day, System.Int32 hour, System.Int32 minute, System.Int32 second, System.Int32 bilisecond)
  - [Method] static System.Data.SqlTypes.SqlDateTime Add(System.Data.SqlTypes.SqlDateTime x, System.TimeSpan t)
  - [Method] static System.Data.SqlTypes.SqlBoolean Equals(System.Data.SqlTypes.SqlDateTime x, System.Data.SqlTypes.SqlDateTime y)
  - [Method] static System.Data.SqlTypes.SqlBoolean GreaterThanOrEqual(System.Data.SqlTypes.SqlDateTime x, System.Data.SqlTypes.SqlDateTime y)
  - [Method] static System.Data.SqlTypes.SqlBoolean LessThanOrEqual(System.Data.SqlTypes.SqlDateTime x, System.Data.SqlTypes.SqlDateTime y)
  - [Method] static System.Data.SqlTypes.SqlBoolean NotEquals(System.Data.SqlTypes.SqlDateTime x, System.Data.SqlTypes.SqlDateTime y)
  - [Method] static System.Data.SqlTypes.SqlDateTime op_Addition(System.Data.SqlTypes.SqlDateTime x, System.TimeSpan t)
  - [Method] static System.DateTime op_Explicit(System.Data.SqlTypes.SqlDateTime x)
  - [Method] static System.Data.SqlTypes.SqlDateTime op_Explicit(System.Data.SqlTypes.SqlString x)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_GreaterThanOrEqual(System.Data.SqlTypes.SqlDateTime x, System.Data.SqlTypes.SqlDateTime y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_Inequality(System.Data.SqlTypes.SqlDateTime x, System.Data.SqlTypes.SqlDateTime y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_LessThanOrEqual(System.Data.SqlTypes.SqlDateTime x, System.Data.SqlTypes.SqlDateTime y)
  - [Method] static System.Data.SqlTypes.SqlDateTime op_Subtraction(System.Data.SqlTypes.SqlDateTime x, System.TimeSpan t)
  - [Method] static System.Data.SqlTypes.SqlDateTime Parse(System.String s)
  - [Method] static System.Data.SqlTypes.SqlDateTime Subtract(System.Data.SqlTypes.SqlDateTime x, System.TimeSpan t)
  - [Method] System.Data.SqlTypes.SqlString ToSqlString()

struct System.Data.SqlTypes.SqlDecimal  [System.Data.dll | kept 41/78, stripped 37]
  - [Ctor] .ctor(System.Byte bPrecision, System.Byte bScale, System.Boolean fPositive, System.Int32 data1, System.Int32 data2, System.Int32 data3, System.Int32 data4)
  - [Ctor] .ctor(System.Byte bPrecision, System.Byte bScale, System.Boolean fPositive, System.Int32[] bits)
  - [Ctor] .ctor(System.Double dVal)
  - [PropertyAccessor] System.Byte[] get_BinData()
  - [PropertyAccessor] System.Byte get_Precision()
  - [Method] static System.Data.SqlTypes.SqlDecimal Abs(System.Data.SqlTypes.SqlDecimal n)
  - [Method] static System.Data.SqlTypes.SqlDecimal Add(System.Data.SqlTypes.SqlDecimal x, System.Data.SqlTypes.SqlDecimal y)
  - [Method] static System.Data.SqlTypes.SqlDecimal AdjustScale(System.Data.SqlTypes.SqlDecimal n, System.Int32 digits, System.Boolean fRound)
  - [Method] static System.Data.SqlTypes.SqlDecimal Ceiling(System.Data.SqlTypes.SqlDecimal n)
  - [Method] static System.Data.SqlTypes.SqlDecimal ConvertToPrecScale(System.Data.SqlTypes.SqlDecimal n, System.Int32 precision, System.Int32 scale)
  - [Method] static System.Data.SqlTypes.SqlDecimal Divide(System.Data.SqlTypes.SqlDecimal x, System.Data.SqlTypes.SqlDecimal y)
  - [Method] static System.Data.SqlTypes.SqlBoolean Equals(System.Data.SqlTypes.SqlDecimal x, System.Data.SqlTypes.SqlDecimal y)
  - [Method] static System.Data.SqlTypes.SqlDecimal Floor(System.Data.SqlTypes.SqlDecimal n)
  - [Method] static System.Data.SqlTypes.SqlBoolean GreaterThanOrEqual(System.Data.SqlTypes.SqlDecimal x, System.Data.SqlTypes.SqlDecimal y)
  - [Method] static System.Data.SqlTypes.SqlBoolean LessThanOrEqual(System.Data.SqlTypes.SqlDecimal x, System.Data.SqlTypes.SqlDecimal y)
  - [Method] static System.Data.SqlTypes.SqlDecimal Multiply(System.Data.SqlTypes.SqlDecimal x, System.Data.SqlTypes.SqlDecimal y)
  - [Method] static System.Data.SqlTypes.SqlBoolean NotEquals(System.Data.SqlTypes.SqlDecimal x, System.Data.SqlTypes.SqlDecimal y)
  - [Method] static System.Data.SqlTypes.SqlDecimal op_Explicit(System.Data.SqlTypes.SqlBoolean x)
  - [Method] static System.Decimal op_Explicit(System.Data.SqlTypes.SqlDecimal x)
  - [Method] static System.Data.SqlTypes.SqlDecimal op_Explicit(System.Data.SqlTypes.SqlDouble x)
  - [Method] static System.Data.SqlTypes.SqlDecimal op_Explicit(System.Data.SqlTypes.SqlSingle x)
  - [Method] static System.Data.SqlTypes.SqlDecimal op_Explicit(System.Data.SqlTypes.SqlString x)
  - [Method] static System.Data.SqlTypes.SqlDecimal op_Explicit(System.Double x)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_GreaterThanOrEqual(System.Data.SqlTypes.SqlDecimal x, System.Data.SqlTypes.SqlDecimal y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_Inequality(System.Data.SqlTypes.SqlDecimal x, System.Data.SqlTypes.SqlDecimal y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_LessThanOrEqual(System.Data.SqlTypes.SqlDecimal x, System.Data.SqlTypes.SqlDecimal y)
  - [Method] static System.Data.SqlTypes.SqlDecimal Power(System.Data.SqlTypes.SqlDecimal n, System.Double exp)
  - [Method] static System.Data.SqlTypes.SqlDecimal Round(System.Data.SqlTypes.SqlDecimal n, System.Int32 position)
  - [Method] static System.Data.SqlTypes.SqlInt32 Sign(System.Data.SqlTypes.SqlDecimal n)
  - [Method] static System.Data.SqlTypes.SqlDecimal Subtract(System.Data.SqlTypes.SqlDecimal x, System.Data.SqlTypes.SqlDecimal y)
  - [Method] System.Data.SqlTypes.SqlBoolean ToSqlBoolean()
  - [Method] System.Data.SqlTypes.SqlByte ToSqlByte()
  - [Method] System.Data.SqlTypes.SqlInt16 ToSqlInt16()
  - [Method] System.Data.SqlTypes.SqlInt32 ToSqlInt32()
  - [Method] System.Data.SqlTypes.SqlSingle ToSqlSingle()
  - [Method] System.Data.SqlTypes.SqlString ToSqlString()
  - [Method] static System.Data.SqlTypes.SqlDecimal Truncate(System.Data.SqlTypes.SqlDecimal n, System.Int32 position)

struct System.Data.SqlTypes.SqlDouble  [System.Data.dll | kept 32/55, stripped 23]
  - [Method] static System.Data.SqlTypes.SqlDouble Add(System.Data.SqlTypes.SqlDouble x, System.Data.SqlTypes.SqlDouble y)
  - [Method] static System.Data.SqlTypes.SqlDouble Divide(System.Data.SqlTypes.SqlDouble x, System.Data.SqlTypes.SqlDouble y)
  - [Method] static System.Data.SqlTypes.SqlBoolean Equals(System.Data.SqlTypes.SqlDouble x, System.Data.SqlTypes.SqlDouble y)
  - [Method] static System.Data.SqlTypes.SqlBoolean GreaterThanOrEqual(System.Data.SqlTypes.SqlDouble x, System.Data.SqlTypes.SqlDouble y)
  - [Method] static System.Data.SqlTypes.SqlBoolean LessThanOrEqual(System.Data.SqlTypes.SqlDouble x, System.Data.SqlTypes.SqlDouble y)
  - [Method] static System.Data.SqlTypes.SqlDouble Multiply(System.Data.SqlTypes.SqlDouble x, System.Data.SqlTypes.SqlDouble y)
  - [Method] static System.Data.SqlTypes.SqlBoolean NotEquals(System.Data.SqlTypes.SqlDouble x, System.Data.SqlTypes.SqlDouble y)
  - [Method] static System.Data.SqlTypes.SqlDouble op_Explicit(System.Data.SqlTypes.SqlBoolean x)
  - [Method] static System.Double op_Explicit(System.Data.SqlTypes.SqlDouble x)
  - [Method] static System.Data.SqlTypes.SqlDouble op_Explicit(System.Data.SqlTypes.SqlString x)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_GreaterThanOrEqual(System.Data.SqlTypes.SqlDouble x, System.Data.SqlTypes.SqlDouble y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_Inequality(System.Data.SqlTypes.SqlDouble x, System.Data.SqlTypes.SqlDouble y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_LessThanOrEqual(System.Data.SqlTypes.SqlDouble x, System.Data.SqlTypes.SqlDouble y)
  - [Method] static System.Data.SqlTypes.SqlDouble Parse(System.String s)
  - [Method] static System.Data.SqlTypes.SqlDouble Subtract(System.Data.SqlTypes.SqlDouble x, System.Data.SqlTypes.SqlDouble y)
  - [Method] System.Data.SqlTypes.SqlBoolean ToSqlBoolean()
  - [Method] System.Data.SqlTypes.SqlByte ToSqlByte()
  - [Method] System.Data.SqlTypes.SqlDecimal ToSqlDecimal()
  - [Method] System.Data.SqlTypes.SqlInt16 ToSqlInt16()
  - [Method] System.Data.SqlTypes.SqlInt32 ToSqlInt32()
  - [Method] System.Data.SqlTypes.SqlInt64 ToSqlInt64()
  - [Method] System.Data.SqlTypes.SqlMoney ToSqlMoney()
  - [Method] System.Data.SqlTypes.SqlString ToSqlString()

struct System.Data.SqlTypes.SqlGuid  [System.Data.dll | kept 14/33, stripped 19]
  - [Ctor] .ctor(System.Byte[] value)
  - [Ctor] .ctor(System.Int32 a, System.Int16 b, System.Int16 c, System.Byte d, System.Byte e, System.Byte f, System.Byte g, System.Byte h, System.Byte i, System.Byte j, System.Byte k)
  - [Ctor] .ctor(System.String s)
  - [Method] static System.Data.SqlTypes.SqlBoolean Equals(System.Data.SqlTypes.SqlGuid x, System.Data.SqlTypes.SqlGuid y)
  - [Method] static System.Data.SqlTypes.SqlBoolean GreaterThan(System.Data.SqlTypes.SqlGuid x, System.Data.SqlTypes.SqlGuid y)
  - [Method] static System.Data.SqlTypes.SqlBoolean GreaterThanOrEqual(System.Data.SqlTypes.SqlGuid x, System.Data.SqlTypes.SqlGuid y)
  - [Method] static System.Data.SqlTypes.SqlBoolean LessThan(System.Data.SqlTypes.SqlGuid x, System.Data.SqlTypes.SqlGuid y)
  - [Method] static System.Data.SqlTypes.SqlBoolean LessThanOrEqual(System.Data.SqlTypes.SqlGuid x, System.Data.SqlTypes.SqlGuid y)
  - [Method] static System.Data.SqlTypes.SqlBoolean NotEquals(System.Data.SqlTypes.SqlGuid x, System.Data.SqlTypes.SqlGuid y)
  - [Method] static System.Data.SqlTypes.SqlGuid op_Explicit(System.Data.SqlTypes.SqlBinary x)
  - [Method] static System.Guid op_Explicit(System.Data.SqlTypes.SqlGuid x)
  - [Method] static System.Data.SqlTypes.SqlGuid op_Explicit(System.Data.SqlTypes.SqlString x)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_GreaterThanOrEqual(System.Data.SqlTypes.SqlGuid x, System.Data.SqlTypes.SqlGuid y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_Inequality(System.Data.SqlTypes.SqlGuid x, System.Data.SqlTypes.SqlGuid y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_LessThanOrEqual(System.Data.SqlTypes.SqlGuid x, System.Data.SqlTypes.SqlGuid y)
  - [Method] static System.Data.SqlTypes.SqlGuid Parse(System.String s)
  - [Method] System.Byte[] ToByteArray()
  - [Method] System.Data.SqlTypes.SqlBinary ToSqlBinary()
  - [Method] System.Data.SqlTypes.SqlString ToSqlString()

struct System.Data.SqlTypes.SqlInt16  [System.Data.dll | kept 28/66, stripped 38]
  - [Method] static System.Data.SqlTypes.SqlInt16 Add(System.Data.SqlTypes.SqlInt16 x, System.Data.SqlTypes.SqlInt16 y)
  - [Method] static System.Data.SqlTypes.SqlInt16 BitwiseAnd(System.Data.SqlTypes.SqlInt16 x, System.Data.SqlTypes.SqlInt16 y)
  - [Method] static System.Data.SqlTypes.SqlInt16 BitwiseOr(System.Data.SqlTypes.SqlInt16 x, System.Data.SqlTypes.SqlInt16 y)
  - [Method] static System.Data.SqlTypes.SqlInt16 Divide(System.Data.SqlTypes.SqlInt16 x, System.Data.SqlTypes.SqlInt16 y)
  - [Method] static System.Data.SqlTypes.SqlBoolean Equals(System.Data.SqlTypes.SqlInt16 x, System.Data.SqlTypes.SqlInt16 y)
  - [Method] static System.Data.SqlTypes.SqlBoolean GreaterThanOrEqual(System.Data.SqlTypes.SqlInt16 x, System.Data.SqlTypes.SqlInt16 y)
  - [Method] static System.Data.SqlTypes.SqlBoolean LessThanOrEqual(System.Data.SqlTypes.SqlInt16 x, System.Data.SqlTypes.SqlInt16 y)
  - [Method] static System.Data.SqlTypes.SqlInt16 Mod(System.Data.SqlTypes.SqlInt16 x, System.Data.SqlTypes.SqlInt16 y)
  - [Method] static System.Data.SqlTypes.SqlInt16 Modulus(System.Data.SqlTypes.SqlInt16 x, System.Data.SqlTypes.SqlInt16 y)
  - [Method] static System.Data.SqlTypes.SqlInt16 Multiply(System.Data.SqlTypes.SqlInt16 x, System.Data.SqlTypes.SqlInt16 y)
  - [Method] static System.Data.SqlTypes.SqlBoolean NotEquals(System.Data.SqlTypes.SqlInt16 x, System.Data.SqlTypes.SqlInt16 y)
  - [Method] static System.Data.SqlTypes.SqlInt16 OnesComplement(System.Data.SqlTypes.SqlInt16 x)
  - [Method] static System.Data.SqlTypes.SqlInt16 op_BitwiseAnd(System.Data.SqlTypes.SqlInt16 x, System.Data.SqlTypes.SqlInt16 y)
  - [Method] static System.Data.SqlTypes.SqlInt16 op_BitwiseOr(System.Data.SqlTypes.SqlInt16 x, System.Data.SqlTypes.SqlInt16 y)
  - [Method] static System.Data.SqlTypes.SqlInt16 op_ExclusiveOr(System.Data.SqlTypes.SqlInt16 x, System.Data.SqlTypes.SqlInt16 y)
  - [Method] static System.Data.SqlTypes.SqlInt16 op_Explicit(System.Data.SqlTypes.SqlBoolean x)
  - [Method] static System.Data.SqlTypes.SqlInt16 op_Explicit(System.Data.SqlTypes.SqlDecimal x)
  - [Method] static System.Data.SqlTypes.SqlInt16 op_Explicit(System.Data.SqlTypes.SqlDouble x)
  - [Method] static System.Int16 op_Explicit(System.Data.SqlTypes.SqlInt16 x)
  - [Method] static System.Data.SqlTypes.SqlInt16 op_Explicit(System.Data.SqlTypes.SqlInt32 x)
  - [Method] static System.Data.SqlTypes.SqlInt16 op_Explicit(System.Data.SqlTypes.SqlMoney x)
  - [Method] static System.Data.SqlTypes.SqlInt16 op_Explicit(System.Data.SqlTypes.SqlSingle x)
  - [Method] static System.Data.SqlTypes.SqlInt16 op_Explicit(System.Data.SqlTypes.SqlString x)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_GreaterThanOrEqual(System.Data.SqlTypes.SqlInt16 x, System.Data.SqlTypes.SqlInt16 y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_Inequality(System.Data.SqlTypes.SqlInt16 x, System.Data.SqlTypes.SqlInt16 y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_LessThanOrEqual(System.Data.SqlTypes.SqlInt16 x, System.Data.SqlTypes.SqlInt16 y)
  - [Method] static System.Data.SqlTypes.SqlInt16 op_Modulus(System.Data.SqlTypes.SqlInt16 x, System.Data.SqlTypes.SqlInt16 y)
  - [Method] static System.Data.SqlTypes.SqlInt16 op_OnesComplement(System.Data.SqlTypes.SqlInt16 x)
  - [Method] static System.Data.SqlTypes.SqlInt16 Parse(System.String s)
  - [Method] static System.Data.SqlTypes.SqlInt16 Subtract(System.Data.SqlTypes.SqlInt16 x, System.Data.SqlTypes.SqlInt16 y)
  - [Method] System.Data.SqlTypes.SqlBoolean ToSqlBoolean()
  - [Method] System.Data.SqlTypes.SqlByte ToSqlByte()
  - [Method] System.Data.SqlTypes.SqlDecimal ToSqlDecimal()
  - [Method] System.Data.SqlTypes.SqlInt32 ToSqlInt32()
  - [Method] System.Data.SqlTypes.SqlMoney ToSqlMoney()
  - [Method] System.Data.SqlTypes.SqlSingle ToSqlSingle()
  - [Method] System.Data.SqlTypes.SqlString ToSqlString()
  - [Method] static System.Data.SqlTypes.SqlInt16 Xor(System.Data.SqlTypes.SqlInt16 x, System.Data.SqlTypes.SqlInt16 y)

struct System.Data.SqlTypes.SqlInt32  [System.Data.dll | kept 29/66, stripped 37]
  - [Method] static System.Data.SqlTypes.SqlInt32 Add(System.Data.SqlTypes.SqlInt32 x, System.Data.SqlTypes.SqlInt32 y)
  - [Method] static System.Data.SqlTypes.SqlInt32 BitwiseAnd(System.Data.SqlTypes.SqlInt32 x, System.Data.SqlTypes.SqlInt32 y)
  - [Method] static System.Data.SqlTypes.SqlInt32 BitwiseOr(System.Data.SqlTypes.SqlInt32 x, System.Data.SqlTypes.SqlInt32 y)
  - [Method] static System.Data.SqlTypes.SqlInt32 Divide(System.Data.SqlTypes.SqlInt32 x, System.Data.SqlTypes.SqlInt32 y)
  - [Method] static System.Data.SqlTypes.SqlBoolean Equals(System.Data.SqlTypes.SqlInt32 x, System.Data.SqlTypes.SqlInt32 y)
  - [Method] static System.Data.SqlTypes.SqlBoolean GreaterThanOrEqual(System.Data.SqlTypes.SqlInt32 x, System.Data.SqlTypes.SqlInt32 y)
  - [Method] static System.Data.SqlTypes.SqlBoolean LessThanOrEqual(System.Data.SqlTypes.SqlInt32 x, System.Data.SqlTypes.SqlInt32 y)
  - [Method] static System.Data.SqlTypes.SqlInt32 Mod(System.Data.SqlTypes.SqlInt32 x, System.Data.SqlTypes.SqlInt32 y)
  - [Method] static System.Data.SqlTypes.SqlInt32 Modulus(System.Data.SqlTypes.SqlInt32 x, System.Data.SqlTypes.SqlInt32 y)
  - [Method] static System.Data.SqlTypes.SqlInt32 Multiply(System.Data.SqlTypes.SqlInt32 x, System.Data.SqlTypes.SqlInt32 y)
  - [Method] static System.Data.SqlTypes.SqlBoolean NotEquals(System.Data.SqlTypes.SqlInt32 x, System.Data.SqlTypes.SqlInt32 y)
  - [Method] static System.Data.SqlTypes.SqlInt32 OnesComplement(System.Data.SqlTypes.SqlInt32 x)
  - [Method] static System.Data.SqlTypes.SqlInt32 op_BitwiseAnd(System.Data.SqlTypes.SqlInt32 x, System.Data.SqlTypes.SqlInt32 y)
  - [Method] static System.Data.SqlTypes.SqlInt32 op_BitwiseOr(System.Data.SqlTypes.SqlInt32 x, System.Data.SqlTypes.SqlInt32 y)
  - [Method] static System.Data.SqlTypes.SqlInt32 op_ExclusiveOr(System.Data.SqlTypes.SqlInt32 x, System.Data.SqlTypes.SqlInt32 y)
  - [Method] static System.Data.SqlTypes.SqlInt32 op_Explicit(System.Data.SqlTypes.SqlBoolean x)
  - [Method] static System.Data.SqlTypes.SqlInt32 op_Explicit(System.Data.SqlTypes.SqlDecimal x)
  - [Method] static System.Data.SqlTypes.SqlInt32 op_Explicit(System.Data.SqlTypes.SqlDouble x)
  - [Method] static System.Int32 op_Explicit(System.Data.SqlTypes.SqlInt32 x)
  - [Method] static System.Data.SqlTypes.SqlInt32 op_Explicit(System.Data.SqlTypes.SqlMoney x)
  - [Method] static System.Data.SqlTypes.SqlInt32 op_Explicit(System.Data.SqlTypes.SqlSingle x)
  - [Method] static System.Data.SqlTypes.SqlInt32 op_Explicit(System.Data.SqlTypes.SqlString x)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_GreaterThanOrEqual(System.Data.SqlTypes.SqlInt32 x, System.Data.SqlTypes.SqlInt32 y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_Inequality(System.Data.SqlTypes.SqlInt32 x, System.Data.SqlTypes.SqlInt32 y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_LessThanOrEqual(System.Data.SqlTypes.SqlInt32 x, System.Data.SqlTypes.SqlInt32 y)
  - [Method] static System.Data.SqlTypes.SqlInt32 op_Modulus(System.Data.SqlTypes.SqlInt32 x, System.Data.SqlTypes.SqlInt32 y)
  - [Method] static System.Data.SqlTypes.SqlInt32 op_OnesComplement(System.Data.SqlTypes.SqlInt32 x)
  - [Method] static System.Data.SqlTypes.SqlInt32 Parse(System.String s)
  - [Method] static System.Data.SqlTypes.SqlInt32 Subtract(System.Data.SqlTypes.SqlInt32 x, System.Data.SqlTypes.SqlInt32 y)
  - [Method] System.Data.SqlTypes.SqlBoolean ToSqlBoolean()
  - [Method] System.Data.SqlTypes.SqlByte ToSqlByte()
  - [Method] System.Data.SqlTypes.SqlDecimal ToSqlDecimal()
  - [Method] System.Data.SqlTypes.SqlInt16 ToSqlInt16()
  - [Method] System.Data.SqlTypes.SqlMoney ToSqlMoney()
  - [Method] System.Data.SqlTypes.SqlSingle ToSqlSingle()
  - [Method] System.Data.SqlTypes.SqlString ToSqlString()
  - [Method] static System.Data.SqlTypes.SqlInt32 Xor(System.Data.SqlTypes.SqlInt32 x, System.Data.SqlTypes.SqlInt32 y)

struct System.Data.SqlTypes.SqlInt64  [System.Data.dll | kept 34/66, stripped 32]
  - [Method] static System.Data.SqlTypes.SqlInt64 Add(System.Data.SqlTypes.SqlInt64 x, System.Data.SqlTypes.SqlInt64 y)
  - [Method] static System.Data.SqlTypes.SqlInt64 BitwiseAnd(System.Data.SqlTypes.SqlInt64 x, System.Data.SqlTypes.SqlInt64 y)
  - [Method] static System.Data.SqlTypes.SqlInt64 BitwiseOr(System.Data.SqlTypes.SqlInt64 x, System.Data.SqlTypes.SqlInt64 y)
  - [Method] static System.Data.SqlTypes.SqlInt64 Divide(System.Data.SqlTypes.SqlInt64 x, System.Data.SqlTypes.SqlInt64 y)
  - [Method] static System.Data.SqlTypes.SqlBoolean Equals(System.Data.SqlTypes.SqlInt64 x, System.Data.SqlTypes.SqlInt64 y)
  - [Method] static System.Data.SqlTypes.SqlBoolean GreaterThanOrEqual(System.Data.SqlTypes.SqlInt64 x, System.Data.SqlTypes.SqlInt64 y)
  - [Method] static System.Data.SqlTypes.SqlBoolean LessThanOrEqual(System.Data.SqlTypes.SqlInt64 x, System.Data.SqlTypes.SqlInt64 y)
  - [Method] static System.Data.SqlTypes.SqlInt64 Mod(System.Data.SqlTypes.SqlInt64 x, System.Data.SqlTypes.SqlInt64 y)
  - [Method] static System.Data.SqlTypes.SqlInt64 Modulus(System.Data.SqlTypes.SqlInt64 x, System.Data.SqlTypes.SqlInt64 y)
  - [Method] static System.Data.SqlTypes.SqlInt64 Multiply(System.Data.SqlTypes.SqlInt64 x, System.Data.SqlTypes.SqlInt64 y)
  - [Method] static System.Data.SqlTypes.SqlBoolean NotEquals(System.Data.SqlTypes.SqlInt64 x, System.Data.SqlTypes.SqlInt64 y)
  - [Method] static System.Data.SqlTypes.SqlInt64 OnesComplement(System.Data.SqlTypes.SqlInt64 x)
  - [Method] static System.Data.SqlTypes.SqlInt64 op_BitwiseAnd(System.Data.SqlTypes.SqlInt64 x, System.Data.SqlTypes.SqlInt64 y)
  - [Method] static System.Data.SqlTypes.SqlInt64 op_BitwiseOr(System.Data.SqlTypes.SqlInt64 x, System.Data.SqlTypes.SqlInt64 y)
  - [Method] static System.Data.SqlTypes.SqlInt64 op_ExclusiveOr(System.Data.SqlTypes.SqlInt64 x, System.Data.SqlTypes.SqlInt64 y)
  - [Method] static System.Data.SqlTypes.SqlInt64 op_Explicit(System.Data.SqlTypes.SqlBoolean x)
  - [Method] static System.Data.SqlTypes.SqlInt64 op_Explicit(System.Data.SqlTypes.SqlDouble x)
  - [Method] static System.Int64 op_Explicit(System.Data.SqlTypes.SqlInt64 x)
  - [Method] static System.Data.SqlTypes.SqlInt64 op_Explicit(System.Data.SqlTypes.SqlMoney x)
  - [Method] static System.Data.SqlTypes.SqlInt64 op_Explicit(System.Data.SqlTypes.SqlSingle x)
  - [Method] static System.Data.SqlTypes.SqlInt64 op_Explicit(System.Data.SqlTypes.SqlString x)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_GreaterThanOrEqual(System.Data.SqlTypes.SqlInt64 x, System.Data.SqlTypes.SqlInt64 y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_Inequality(System.Data.SqlTypes.SqlInt64 x, System.Data.SqlTypes.SqlInt64 y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_LessThanOrEqual(System.Data.SqlTypes.SqlInt64 x, System.Data.SqlTypes.SqlInt64 y)
  - [Method] static System.Data.SqlTypes.SqlInt64 op_OnesComplement(System.Data.SqlTypes.SqlInt64 x)
  - [Method] static System.Data.SqlTypes.SqlInt64 Parse(System.String s)
  - [Method] static System.Data.SqlTypes.SqlInt64 Subtract(System.Data.SqlTypes.SqlInt64 x, System.Data.SqlTypes.SqlInt64 y)
  - [Method] System.Data.SqlTypes.SqlBoolean ToSqlBoolean()
  - [Method] System.Data.SqlTypes.SqlMoney ToSqlMoney()
  - [Method] System.Data.SqlTypes.SqlSingle ToSqlSingle()
  - [Method] System.Data.SqlTypes.SqlString ToSqlString()
  - [Method] static System.Data.SqlTypes.SqlInt64 Xor(System.Data.SqlTypes.SqlInt64 x, System.Data.SqlTypes.SqlInt64 y)

struct System.Data.SqlTypes.SqlMoney  [System.Data.dll | kept 36/64, stripped 28]
  - [Ctor] .ctor(System.Double value)
  - [Method] static System.Data.SqlTypes.SqlMoney Add(System.Data.SqlTypes.SqlMoney x, System.Data.SqlTypes.SqlMoney y)
  - [Method] static System.Data.SqlTypes.SqlMoney Divide(System.Data.SqlTypes.SqlMoney x, System.Data.SqlTypes.SqlMoney y)
  - [Method] static System.Data.SqlTypes.SqlBoolean Equals(System.Data.SqlTypes.SqlMoney x, System.Data.SqlTypes.SqlMoney y)
  - [Method] static System.Data.SqlTypes.SqlBoolean GreaterThanOrEqual(System.Data.SqlTypes.SqlMoney x, System.Data.SqlTypes.SqlMoney y)
  - [Method] static System.Data.SqlTypes.SqlBoolean LessThanOrEqual(System.Data.SqlTypes.SqlMoney x, System.Data.SqlTypes.SqlMoney y)
  - [Method] static System.Data.SqlTypes.SqlMoney Multiply(System.Data.SqlTypes.SqlMoney x, System.Data.SqlTypes.SqlMoney y)
  - [Method] static System.Data.SqlTypes.SqlBoolean NotEquals(System.Data.SqlTypes.SqlMoney x, System.Data.SqlTypes.SqlMoney y)
  - [Method] static System.Data.SqlTypes.SqlMoney op_Explicit(System.Data.SqlTypes.SqlBoolean x)
  - [Method] static System.Data.SqlTypes.SqlMoney op_Explicit(System.Data.SqlTypes.SqlDouble x)
  - [Method] static System.Decimal op_Explicit(System.Data.SqlTypes.SqlMoney x)
  - [Method] static System.Data.SqlTypes.SqlMoney op_Explicit(System.Data.SqlTypes.SqlSingle x)
  - [Method] static System.Data.SqlTypes.SqlMoney op_Explicit(System.Data.SqlTypes.SqlString x)
  - [Method] static System.Data.SqlTypes.SqlMoney op_Explicit(System.Double x)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_GreaterThanOrEqual(System.Data.SqlTypes.SqlMoney x, System.Data.SqlTypes.SqlMoney y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_Inequality(System.Data.SqlTypes.SqlMoney x, System.Data.SqlTypes.SqlMoney y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_LessThanOrEqual(System.Data.SqlTypes.SqlMoney x, System.Data.SqlTypes.SqlMoney y)
  - [Method] static System.Data.SqlTypes.SqlMoney Parse(System.String s)
  - [Method] static System.Data.SqlTypes.SqlMoney Subtract(System.Data.SqlTypes.SqlMoney x, System.Data.SqlTypes.SqlMoney y)
  - [Method] System.Int32 ToInt32()
  - [Method] System.Int64 ToInt64()
  - [Method] System.Data.SqlTypes.SqlBoolean ToSqlBoolean()
  - [Method] System.Data.SqlTypes.SqlByte ToSqlByte()
  - [Method] System.Data.SqlTypes.SqlInt16 ToSqlInt16()
  - [Method] System.Data.SqlTypes.SqlInt32 ToSqlInt32()
  - [Method] System.Data.SqlTypes.SqlInt64 ToSqlInt64()
  - [Method] System.Data.SqlTypes.SqlSingle ToSqlSingle()
  - [Method] System.Data.SqlTypes.SqlString ToSqlString()

struct System.Data.SqlTypes.SqlSingle  [System.Data.dll | kept 33/56, stripped 23]
  - [Method] static System.Data.SqlTypes.SqlSingle Add(System.Data.SqlTypes.SqlSingle x, System.Data.SqlTypes.SqlSingle y)
  - [Method] static System.Data.SqlTypes.SqlSingle Divide(System.Data.SqlTypes.SqlSingle x, System.Data.SqlTypes.SqlSingle y)
  - [Method] static System.Data.SqlTypes.SqlBoolean Equals(System.Data.SqlTypes.SqlSingle x, System.Data.SqlTypes.SqlSingle y)
  - [Method] static System.Data.SqlTypes.SqlBoolean GreaterThanOrEqual(System.Data.SqlTypes.SqlSingle x, System.Data.SqlTypes.SqlSingle y)
  - [Method] static System.Data.SqlTypes.SqlBoolean LessThanOrEqual(System.Data.SqlTypes.SqlSingle x, System.Data.SqlTypes.SqlSingle y)
  - [Method] static System.Data.SqlTypes.SqlSingle Multiply(System.Data.SqlTypes.SqlSingle x, System.Data.SqlTypes.SqlSingle y)
  - [Method] static System.Data.SqlTypes.SqlBoolean NotEquals(System.Data.SqlTypes.SqlSingle x, System.Data.SqlTypes.SqlSingle y)
  - [Method] static System.Data.SqlTypes.SqlSingle op_Explicit(System.Data.SqlTypes.SqlBoolean x)
  - [Method] static System.Single op_Explicit(System.Data.SqlTypes.SqlSingle x)
  - [Method] static System.Data.SqlTypes.SqlSingle op_Explicit(System.Data.SqlTypes.SqlString x)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_GreaterThanOrEqual(System.Data.SqlTypes.SqlSingle x, System.Data.SqlTypes.SqlSingle y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_Inequality(System.Data.SqlTypes.SqlSingle x, System.Data.SqlTypes.SqlSingle y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_LessThanOrEqual(System.Data.SqlTypes.SqlSingle x, System.Data.SqlTypes.SqlSingle y)
  - [Method] static System.Data.SqlTypes.SqlSingle Parse(System.String s)
  - [Method] static System.Data.SqlTypes.SqlSingle Subtract(System.Data.SqlTypes.SqlSingle x, System.Data.SqlTypes.SqlSingle y)
  - [Method] System.Data.SqlTypes.SqlBoolean ToSqlBoolean()
  - [Method] System.Data.SqlTypes.SqlByte ToSqlByte()
  - [Method] System.Data.SqlTypes.SqlDecimal ToSqlDecimal()
  - [Method] System.Data.SqlTypes.SqlInt16 ToSqlInt16()
  - [Method] System.Data.SqlTypes.SqlInt32 ToSqlInt32()
  - [Method] System.Data.SqlTypes.SqlInt64 ToSqlInt64()
  - [Method] System.Data.SqlTypes.SqlMoney ToSqlMoney()
  - [Method] System.Data.SqlTypes.SqlString ToSqlString()

struct System.Data.SqlTypes.SqlString  [System.Data.dll | kept 21/69, stripped 48]
  - [Ctor] .ctor(System.Int32 lcid, System.Data.SqlTypes.SqlCompareOptions compareOptions, System.Byte[] data)
  - [Ctor] .ctor(System.Int32 lcid, System.Data.SqlTypes.SqlCompareOptions compareOptions, System.Byte[] data, System.Boolean fUnicode)
  - [Ctor] .ctor(System.Int32 lcid, System.Data.SqlTypes.SqlCompareOptions compareOptions, System.Byte[] data, System.Int32 index, System.Int32 count)
  - [Ctor] .ctor(System.Int32 lcid, System.Data.SqlTypes.SqlCompareOptions compareOptions, System.Byte[] data, System.Int32 index, System.Int32 count, System.Boolean fUnicode)
  - [Ctor] .ctor(System.String data, System.Int32 lcid)
  - [PropertyAccessor] System.Globalization.CompareInfo get_CompareInfo()
  - [PropertyAccessor] System.Globalization.CultureInfo get_CultureInfo()
  - [PropertyAccessor] System.Int32 get_LCID()
  - [PropertyAccessor] System.Data.SqlTypes.SqlCompareOptions get_SqlCompareOptions()
  - [Method] static System.Data.SqlTypes.SqlString Add(System.Data.SqlTypes.SqlString x, System.Data.SqlTypes.SqlString y)
  - [Method] System.Data.SqlTypes.SqlString Clone()
  - [Method] static System.Data.SqlTypes.SqlString Concat(System.Data.SqlTypes.SqlString x, System.Data.SqlTypes.SqlString y)
  - [Method] static System.Data.SqlTypes.SqlBoolean Equals(System.Data.SqlTypes.SqlString x, System.Data.SqlTypes.SqlString y)
  - [Method] System.Byte[] GetNonUnicodeBytes()
  - [Method] System.Byte[] GetUnicodeBytes()
  - [Method] static System.Data.SqlTypes.SqlBoolean GreaterThan(System.Data.SqlTypes.SqlString x, System.Data.SqlTypes.SqlString y)
  - [Method] static System.Data.SqlTypes.SqlBoolean GreaterThanOrEqual(System.Data.SqlTypes.SqlString x, System.Data.SqlTypes.SqlString y)
  - [Method] static System.Data.SqlTypes.SqlBoolean LessThan(System.Data.SqlTypes.SqlString x, System.Data.SqlTypes.SqlString y)
  - [Method] static System.Data.SqlTypes.SqlBoolean LessThanOrEqual(System.Data.SqlTypes.SqlString x, System.Data.SqlTypes.SqlString y)
  - [Method] static System.Data.SqlTypes.SqlBoolean NotEquals(System.Data.SqlTypes.SqlString x, System.Data.SqlTypes.SqlString y)
  - [Method] static System.Data.SqlTypes.SqlString op_Explicit(System.Data.SqlTypes.SqlBoolean x)
  - [Method] static System.Data.SqlTypes.SqlString op_Explicit(System.Data.SqlTypes.SqlByte x)
  - [Method] static System.Data.SqlTypes.SqlString op_Explicit(System.Data.SqlTypes.SqlDateTime x)
  - [Method] static System.Data.SqlTypes.SqlString op_Explicit(System.Data.SqlTypes.SqlDecimal x)
  - [Method] static System.Data.SqlTypes.SqlString op_Explicit(System.Data.SqlTypes.SqlDouble x)
  - [Method] static System.Data.SqlTypes.SqlString op_Explicit(System.Data.SqlTypes.SqlGuid x)
  - [Method] static System.Data.SqlTypes.SqlString op_Explicit(System.Data.SqlTypes.SqlInt16 x)
  - [Method] static System.Data.SqlTypes.SqlString op_Explicit(System.Data.SqlTypes.SqlInt32 x)
  - [Method] static System.Data.SqlTypes.SqlString op_Explicit(System.Data.SqlTypes.SqlInt64 x)
  - [Method] static System.Data.SqlTypes.SqlString op_Explicit(System.Data.SqlTypes.SqlMoney x)
  - [Method] static System.Data.SqlTypes.SqlString op_Explicit(System.Data.SqlTypes.SqlSingle x)
  - [Method] static System.String op_Explicit(System.Data.SqlTypes.SqlString x)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_GreaterThan(System.Data.SqlTypes.SqlString x, System.Data.SqlTypes.SqlString y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_GreaterThanOrEqual(System.Data.SqlTypes.SqlString x, System.Data.SqlTypes.SqlString y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_Inequality(System.Data.SqlTypes.SqlString x, System.Data.SqlTypes.SqlString y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_LessThan(System.Data.SqlTypes.SqlString x, System.Data.SqlTypes.SqlString y)
  - [Method] static System.Data.SqlTypes.SqlBoolean op_LessThanOrEqual(System.Data.SqlTypes.SqlString x, System.Data.SqlTypes.SqlString y)
  - [Method] System.Data.SqlTypes.SqlBoolean ToSqlBoolean()
  - [Method] System.Data.SqlTypes.SqlByte ToSqlByte()
  - [Method] System.Data.SqlTypes.SqlDateTime ToSqlDateTime()
  - [Method] System.Data.SqlTypes.SqlDecimal ToSqlDecimal()
  - [Method] System.Data.SqlTypes.SqlDouble ToSqlDouble()
  - [Method] System.Data.SqlTypes.SqlGuid ToSqlGuid()
  - [Method] System.Data.SqlTypes.SqlInt16 ToSqlInt16()
  - [Method] System.Data.SqlTypes.SqlInt32 ToSqlInt32()
  - [Method] System.Data.SqlTypes.SqlInt64 ToSqlInt64()
  - [Method] System.Data.SqlTypes.SqlMoney ToSqlMoney()
  - [Method] System.Data.SqlTypes.SqlSingle ToSqlSingle()

class System.Data.SqlTypes.SqlXml  [System.Data.dll | kept 4/8, stripped 4]
  - [Ctor] .ctor(System.IO.Stream value)
  - [Ctor] .ctor(System.Xml.XmlReader value)
  - [PropertyAccessor] static System.Data.SqlTypes.SqlXml get_Null()
  - [PropertyAccessor] System.String get_Value()

```

### `System.Diagnostics`（14 个类型）

```text
class System.Diagnostics.BooleanSwitch  [System.dll | kept 1/5, stripped 4]
  - [Ctor] .ctor(System.String displayName, System.String description, System.String defaultSwitchValue)
  - [PropertyAccessor] System.Boolean get_Enabled()
  - [PropertyAccessor] System.Void set_Enabled(System.Boolean value)
  - [Method] System.Void OnValueChanged()

class System.Diagnostics.Debugger  [mscorlib.dll | kept 2/7, stripped 5]
  - [PropertyAccessor] static System.Boolean get_IsAttached()
  - [Method] static System.Void Break()
  - [Method] static System.Boolean IsLogging()
  - [Method] static System.Boolean Launch()
  - [Method] static System.Void Log(System.Int32 level, System.String category, System.String message)

class System.Diagnostics.DebuggerDisplayAttribute  [mscorlib.dll | kept 3/10, stripped 7]
  - [PropertyAccessor] System.String get_Name()
  - [PropertyAccessor] System.Type get_Target()
  - [PropertyAccessor] System.Void set_Target(System.Type value)
  - [PropertyAccessor] System.String get_TargetTypeName()
  - [PropertyAccessor] System.Void set_TargetTypeName(System.String value)
  - [PropertyAccessor] System.String get_Type()
  - [PropertyAccessor] System.String get_Value()

class System.Diagnostics.DebuggerTypeProxyAttribute  [mscorlib.dll | kept 1/7, stripped 6]
  - [Ctor] .ctor(System.String typeName)
  - [PropertyAccessor] System.String get_ProxyTypeName()
  - [PropertyAccessor] System.Type get_Target()
  - [PropertyAccessor] System.Void set_Target(System.Type value)
  - [PropertyAccessor] System.String get_TargetTypeName()
  - [PropertyAccessor] System.Void set_TargetTypeName(System.String value)

class System.Diagnostics.Process  [System.dll | kept 22/95, stripped 73]
  - [PropertyAccessor] System.Int32 get_BasePriority()
  - [PropertyAccessor] System.Boolean get_EnableRaisingEvents()
  - [PropertyAccessor] System.Int32 get_ExitCode()
  - [PropertyAccessor] System.DateTime get_ExitTime()
  - [PropertyAccessor] System.Int32 get_HandleCount()
  - [PropertyAccessor] System.String get_MachineName()
  - [PropertyAccessor] System.Diagnostics.ProcessModule get_MainModule()
  - [PropertyAccessor] System.IntPtr get_MainWindowHandle()
  - [PropertyAccessor] System.String get_MainWindowTitle()
  - [PropertyAccessor] System.IntPtr get_MaxWorkingSet()
  - [PropertyAccessor] System.Void set_MaxWorkingSet(System.IntPtr value)
  - [PropertyAccessor] System.IntPtr get_MinWorkingSet()
  - [PropertyAccessor] System.Void set_MinWorkingSet(System.IntPtr value)
  - [PropertyAccessor] System.Diagnostics.ProcessModuleCollection get_Modules()
  - [PropertyAccessor] System.Int32 get_NonpagedSystemMemorySize()
  - [PropertyAccessor] System.Int64 get_NonpagedSystemMemorySize64()
  - [PropertyAccessor] System.Int32 get_PagedMemorySize()
  - [PropertyAccessor] System.Int64 get_PagedMemorySize64()
  - [PropertyAccessor] System.Int32 get_PagedSystemMemorySize()
  - [PropertyAccessor] System.Int64 get_PagedSystemMemorySize64()
  - [PropertyAccessor] System.Int32 get_PeakPagedMemorySize()
  - [PropertyAccessor] System.Int64 get_PeakPagedMemorySize64()
  - [PropertyAccessor] System.Int32 get_PeakVirtualMemorySize()
  - [PropertyAccessor] System.Int64 get_PeakVirtualMemorySize64()
  - [PropertyAccessor] System.Int32 get_PeakWorkingSet()
  - [PropertyAccessor] System.Int64 get_PeakWorkingSet64()
  - [PropertyAccessor] System.Boolean get_PriorityBoostEnabled()
  - [PropertyAccessor] System.Void set_PriorityBoostEnabled(System.Boolean value)
  - [PropertyAccessor] System.Diagnostics.ProcessPriorityClass get_PriorityClass()
  - [PropertyAccessor] System.Void set_PriorityClass(System.Diagnostics.ProcessPriorityClass value)
  - [PropertyAccessor] System.Int32 get_PrivateMemorySize()
  - [PropertyAccessor] System.Int64 get_PrivateMemorySize64()
  - [PropertyAccessor] System.TimeSpan get_PrivilegedProcessorTime()
  - [PropertyAccessor] System.IntPtr get_ProcessorAffinity()
  - [PropertyAccessor] System.Void set_ProcessorAffinity(System.IntPtr value)
  - [PropertyAccessor] System.Boolean get_Responding()
  - [PropertyAccessor] Microsoft.Win32.SafeHandles.SafeProcessHandle get_SafeHandle()
  - [PropertyAccessor] System.Int32 get_SessionId()
  - [PropertyAccessor] System.DateTime get_StartTime()
  - [PropertyAccessor] System.Void set_SynchronizingObject(System.ComponentModel.ISynchronizeInvoke value)
  - [PropertyAccessor] System.Diagnostics.ProcessThreadCollection get_Threads()
  - [PropertyAccessor] System.TimeSpan get_TotalProcessorTime()
  - [PropertyAccessor] System.TimeSpan get_UserProcessorTime()
  - [PropertyAccessor] System.Int32 get_VirtualMemorySize()
  - [PropertyAccessor] System.Int64 get_VirtualMemorySize64()
  - [PropertyAccessor] System.Int32 get_WorkingSet()
  - [PropertyAccessor] System.Int64 get_WorkingSet64()
  - [EventAccessor] System.Void add_ErrorDataReceived(System.Diagnostics.DataReceivedEventHandler value)
  - [EventAccessor] System.Void remove_ErrorDataReceived(System.Diagnostics.DataReceivedEventHandler value)
  - [EventAccessor] System.Void add_Exited(System.EventHandler value)
  - [EventAccessor] System.Void remove_Exited(System.EventHandler value)
  - [EventAccessor] System.Void add_OutputDataReceived(System.Diagnostics.DataReceivedEventHandler value)
  - [EventAccessor] System.Void remove_OutputDataReceived(System.Diagnostics.DataReceivedEventHandler value)
  - [Method] System.Void BeginErrorReadLine()
  - [Method] System.Void BeginOutputReadLine()
  - [Method] System.Void CancelErrorRead()
  - [Method] System.Void CancelOutputRead()
  - [Method] System.Boolean CloseMainWindow()
  - [Method] static System.Void EnterDebugMode()
  - [Method] static System.Diagnostics.Process GetProcessById(System.Int32 processId)
  - [Method] static System.Diagnostics.Process GetProcessById(System.Int32 processId, System.String machineName)
  - [Method] static System.Diagnostics.Process[] GetProcesses()
  - [Method] static System.Diagnostics.Process[] GetProcesses(System.String machineName)
  - [Method] static System.Diagnostics.Process[] GetProcessesByName(System.String processName)
  - [Method] static System.Diagnostics.Process[] GetProcessesByName(System.String processName, System.String machineName)
  - [Method] System.Void Kill()
  - [Method] static System.Void LeaveDebugMode()
  - [Method] static System.Diagnostics.Process Start(System.String fileName)
  - [Method] static System.Diagnostics.Process Start(System.String fileName, System.String arguments)
  - [Method] static System.Diagnostics.Process Start(System.String fileName, System.String userName, System.Security.SecureString password, System.String domain)
  - [Method] static System.Diagnostics.Process Start(System.String fileName, System.String arguments, System.String userName, System.Security.SecureString password, System.String domain)
  - [Method] System.Boolean WaitForInputIdle()
  - [Method] System.Boolean WaitForInputIdle(System.Int32 milliseconds)

class System.Diagnostics.ProcessModuleCollection  [System.dll | kept 0/6, stripped 6]
  - [Ctor] .ctor()
  - [Ctor] .ctor(System.Diagnostics.ProcessModule[] processModules)
  - [PropertyAccessor] System.Diagnostics.ProcessModule get_Item(System.Int32 index)
  - [Method] System.Boolean Contains(System.Diagnostics.ProcessModule module)
  - [Method] System.Void CopyTo(System.Diagnostics.ProcessModule[] array, System.Int32 index)
  - [Method] System.Int32 IndexOf(System.Diagnostics.ProcessModule module)

class System.Diagnostics.ProcessStartInfo  [System.dll | kept 25/44, stripped 19]
  - [Ctor] .ctor()
  - [Ctor] .ctor(System.String fileName, System.String arguments)
  - [PropertyAccessor] System.Boolean get_CreateNoWindow()
  - [PropertyAccessor] System.Void set_Domain(System.String value)
  - [PropertyAccessor] System.Collections.Generic.IDictionary`2<System.String,System.String> get_Environment()
  - [PropertyAccessor] System.Boolean get_ErrorDialog()
  - [PropertyAccessor] System.IntPtr get_ErrorDialogParentHandle()
  - [PropertyAccessor] System.Void set_ErrorDialogParentHandle(System.IntPtr value)
  - [PropertyAccessor] System.Void set_LoadUserProfile(System.Boolean value)
  - [PropertyAccessor] System.Void set_Password(System.Security.SecureString value)
  - [PropertyAccessor] System.String get_PasswordInClearText()
  - [PropertyAccessor] System.Void set_PasswordInClearText(System.String value)
  - [PropertyAccessor] System.Void set_UserName(System.String value)
  - [PropertyAccessor] System.String get_Verb()
  - [PropertyAccessor] System.Void set_Verb(System.String value)
  - [PropertyAccessor] System.String[] get_Verbs()
  - [PropertyAccessor] System.Diagnostics.ProcessWindowStyle get_WindowStyle()
  - [PropertyAccessor] System.Void set_WindowStyle(System.Diagnostics.ProcessWindowStyle value)
  - [PropertyAccessor] System.Void set_WorkingDirectory(System.String value)

class System.Diagnostics.ProcessThreadCollection  [System.dll | kept 0/9, stripped 9]
  - [Ctor] .ctor()
  - [Ctor] .ctor(System.Diagnostics.ProcessThread[] processThreads)
  - [PropertyAccessor] System.Diagnostics.ProcessThread get_Item(System.Int32 index)
  - [Method] System.Int32 Add(System.Diagnostics.ProcessThread thread)
  - [Method] System.Boolean Contains(System.Diagnostics.ProcessThread thread)
  - [Method] System.Void CopyTo(System.Diagnostics.ProcessThread[] array, System.Int32 index)
  - [Method] System.Int32 IndexOf(System.Diagnostics.ProcessThread thread)
  - [Method] System.Void Insert(System.Int32 index, System.Diagnostics.ProcessThread thread)
  - [Method] System.Void Remove(System.Diagnostics.ProcessThread thread)

class System.Diagnostics.StackFrame  [mscorlib.dll | kept 9/14, stripped 5]
  - [Ctor] .ctor(System.Boolean fNeedFileInfo)
  - [Ctor] .ctor(System.Int32 skipFrames)
  - [Ctor] .ctor(System.String fileName, System.Int32 lineNumber)
  - [Ctor] .ctor(System.String fileName, System.Int32 lineNumber, System.Int32 colNumber)
  - [Method] System.Int32 GetFileColumnNumber()

class System.Diagnostics.StackTrace  [mscorlib.dll | kept 9/14, stripped 5]
  - [Ctor] .ctor(System.Diagnostics.StackFrame frame)
  - [Ctor] .ctor(System.Exception e)
  - [Ctor] .ctor(System.Exception e, System.Int32 skipFrames)
  - [Ctor] .ctor(System.Int32 skipFrames)
  - [Method] System.Diagnostics.StackFrame[] GetFrames()

class System.Diagnostics.Stopwatch  [System.dll | kept 10/13, stripped 3]
  - [PropertyAccessor] System.Boolean get_IsRunning()
  - [Method] System.Void Reset()
  - [Method] System.Void Restart()

class System.Diagnostics.Switch  [System.dll | kept 2/12, stripped 10]
  - [PropertyAccessor] System.Collections.Specialized.StringDictionary get_Attributes()
  - [PropertyAccessor] System.String get_Description()
  - [PropertyAccessor] System.String get_DisplayName()
  - [PropertyAccessor] System.Int32 get_SwitchSetting()
  - [PropertyAccessor] System.Void set_SwitchSetting(System.Int32 value)
  - [PropertyAccessor] System.String get_Value()
  - [PropertyAccessor] System.Void set_Value(System.String value)
  - [Method] System.String[] GetSupportedAttributes()
  - [Method] System.Void OnSwitchSettingChanged()
  - [Method] System.Void OnValueChanged()

class System.Diagnostics.SwitchLevelAttribute  [System.dll | kept 2/3, stripped 1]
  - [PropertyAccessor] System.Type get_SwitchLevelType()

class System.Diagnostics.TraceSwitch  [System.dll | kept 1/10, stripped 9]
  - [Ctor] .ctor(System.String displayName, System.String description, System.String defaultSwitchValue)
  - [PropertyAccessor] System.Diagnostics.TraceLevel get_Level()
  - [PropertyAccessor] System.Void set_Level(System.Diagnostics.TraceLevel value)
  - [PropertyAccessor] System.Boolean get_TraceError()
  - [PropertyAccessor] System.Boolean get_TraceInfo()
  - [PropertyAccessor] System.Boolean get_TraceVerbose()
  - [PropertyAccessor] System.Boolean get_TraceWarning()
  - [Method] System.Void OnSwitchSettingChanged()
  - [Method] System.Void OnValueChanged()

```

### `System.Diagnostics.Contracts`（1 个类型）

```text
class System.Diagnostics.Contracts.Contract  [mscorlib.dll | kept 1/24, stripped 23]
  - [EventAccessor] static System.Void add_ContractFailed(System.EventHandler`1<System.Diagnostics.Contracts.ContractFailedEventArgs> value)
  - [EventAccessor] static System.Void remove_ContractFailed(System.EventHandler`1<System.Diagnostics.Contracts.ContractFailedEventArgs> value)
  - [Method] static System.Void Assert(System.Boolean condition)
  - [Method] static System.Void Assert(System.Boolean condition, System.String userMessage)
  - [Method] static System.Void Assume(System.Boolean condition)
  - [Method] static System.Void Assume(System.Boolean condition, System.String userMessage)
  - [Method] static System.Void EndContractBlock()
  - [Method] static System.Void Ensures(System.Boolean condition)
  - [Method] static System.Void Ensures(System.Boolean condition, System.String userMessage)
  - [Method] static System.Void EnsuresOnThrow<TException>(System.Boolean condition)
  - [Method] static System.Void EnsuresOnThrow<TException>(System.Boolean condition, System.String userMessage)
  - [Method] static System.Boolean Exists(System.Int32 fromInclusive, System.Int32 toExclusive, System.Predicate`1<System.Int32> predicate)
  - [Method] static System.Boolean Exists<T>(System.Collections.Generic.IEnumerable`1<!!0> collection, System.Predicate`1<!!0> predicate)
  - [Method] static System.Boolean ForAll(System.Int32 fromInclusive, System.Int32 toExclusive, System.Predicate`1<System.Int32> predicate)
  - [Method] static System.Void Invariant(System.Boolean condition)
  - [Method] static System.Void Invariant(System.Boolean condition, System.String userMessage)
  - [Method] static !!0 OldValue<T>(!!0 value)
  - [Method] static System.Void Requires(System.Boolean condition)
  - [Method] static System.Void Requires(System.Boolean condition, System.String userMessage)
  - [Method] static System.Void Requires<TException>(System.Boolean condition)
  - [Method] static System.Void Requires<TException>(System.Boolean condition, System.String userMessage)
  - [Method] static !!0 Result<T>()
  - [Method] static !!0 ValueAtReturn<T>(!!0& value)

```

### `System.Diagnostics.Tracing`（3 个类型）

```text
class System.Diagnostics.Tracing.EventAttribute  [mscorlib.dll | kept 4/20, stripped 16]
  - [PropertyAccessor] System.Diagnostics.Tracing.EventActivityOptions get_ActivityOptions()
  - [PropertyAccessor] System.Void set_ActivityOptions(System.Diagnostics.Tracing.EventActivityOptions value)
  - [PropertyAccessor] System.Diagnostics.Tracing.EventChannel get_Channel()
  - [PropertyAccessor] System.Void set_Channel(System.Diagnostics.Tracing.EventChannel value)
  - [PropertyAccessor] System.Int32 get_EventId()
  - [PropertyAccessor] System.Diagnostics.Tracing.EventKeywords get_Keywords()
  - [PropertyAccessor] System.Diagnostics.Tracing.EventLevel get_Level()
  - [PropertyAccessor] System.String get_Message()
  - [PropertyAccessor] System.Diagnostics.Tracing.EventOpcode get_Opcode()
  - [PropertyAccessor] System.Void set_Opcode(System.Diagnostics.Tracing.EventOpcode value)
  - [PropertyAccessor] System.Diagnostics.Tracing.EventTags get_Tags()
  - [PropertyAccessor] System.Void set_Tags(System.Diagnostics.Tracing.EventTags value)
  - [PropertyAccessor] System.Diagnostics.Tracing.EventTask get_Task()
  - [PropertyAccessor] System.Void set_Task(System.Diagnostics.Tracing.EventTask value)
  - [PropertyAccessor] System.Byte get_Version()
  - [PropertyAccessor] System.Void set_Version(System.Byte value)

class System.Diagnostics.Tracing.EventSource  [mscorlib.dll | kept 17/58, stripped 41]
  - [Ctor] .ctor(System.Boolean throwOnEventWriteErrors)
  - [Ctor] .ctor(System.Diagnostics.Tracing.EventSourceSettings settings)
  - [Ctor] .ctor(System.Diagnostics.Tracing.EventSourceSettings settings, System.String[] traits)
  - [Ctor] .ctor(System.String eventSourceName, System.Diagnostics.Tracing.EventSourceSettings config)
  - [Ctor] .ctor(System.String eventSourceName, System.Diagnostics.Tracing.EventSourceSettings config, System.String[] traits)
  - [PropertyAccessor] System.Exception get_ConstructionException()
  - [PropertyAccessor] static System.Guid get_CurrentThreadActivityId()
  - [PropertyAccessor] System.Guid get_Guid()
  - [PropertyAccessor] System.String get_Name()
  - [PropertyAccessor] System.Diagnostics.Tracing.EventSourceSettings get_Settings()
  - [EventAccessor] System.Void add_EventCommandExecuted(System.EventHandler`1<System.Diagnostics.Tracing.EventCommandEventArgs> value)
  - [EventAccessor] System.Void remove_EventCommandExecuted(System.EventHandler`1<System.Diagnostics.Tracing.EventCommandEventArgs> value)
  - [Method] static System.String GenerateManifest(System.Type eventSourceType, System.String assemblyPathToIncludeInManifest)
  - [Method] static System.String GenerateManifest(System.Type eventSourceType, System.String assemblyPathToIncludeInManifest, System.Diagnostics.Tracing.EventManifestOptions flags)
  - [Method] static System.Guid GetGuid(System.Type eventSourceType)
  - [Method] static System.String GetName(System.Type eventSourceType)
  - [Method] static System.Collections.Generic.IEnumerable`1<System.Diagnostics.Tracing.EventSource> GetSources()
  - [Method] System.String GetTrait(System.String key)
  - [Method] System.Boolean IsEnabled(System.Diagnostics.Tracing.EventLevel level, System.Diagnostics.Tracing.EventKeywords keywords, System.Diagnostics.Tracing.EventChannel channel)
  - [Method] System.Void OnEventCommand(System.Diagnostics.Tracing.EventCommandEventArgs command)
  - [Method] static System.Void SendCommand(System.Diagnostics.Tracing.EventSource eventSource, System.Diagnostics.Tracing.EventCommand command, System.Collections.Generic.IDictionary`2<System.String,System.String> commandArguments)
  - [Method] static System.Void SetCurrentThreadActivityId(System.Guid activityId)
  - [Method] static System.Void SetCurrentThreadActivityId(System.Guid activityId, System.Guid& oldActivityThatWillContinue)
  - [Method] System.Void Write(System.String eventName)
  - [Method] System.Void Write(System.String eventName, System.Diagnostics.Tracing.EventSourceOptions options)
  - [Method] System.Void Write<T>(System.String eventName, !!0 data)
  - [Method] System.Void Write<T>(System.String eventName, System.Diagnostics.Tracing.EventSourceOptions options, !!0 data)
  - [Method] System.Void Write<T>(System.String eventName, System.Diagnostics.Tracing.EventSourceOptions& options, !!0& data)
  - [Method] System.Void Write<T>(System.String eventName, System.Diagnostics.Tracing.EventSourceOptions& options, System.Guid& activityId, System.Guid& relatedActivityId, !!0& data)
  - [Method] System.Void WriteEvent(System.Int32 eventId)
  - [Method] System.Void WriteEvent(System.Int32 eventId, System.Byte[] arg1)
  - [Method] System.Void WriteEvent(System.Int32 eventId, System.Int32 arg1, System.String arg2)
  - [Method] System.Void WriteEvent(System.Int32 eventId, System.Int64 arg1, System.Byte[] arg2)
  - [Method] System.Void WriteEvent(System.Int32 eventId, System.Int64 arg1, System.Int64 arg2)
  - [Method] System.Void WriteEvent(System.Int32 eventId, System.Int64 arg1, System.Int64 arg2, System.Int64 arg3)
  - [Method] System.Void WriteEvent(System.Int32 eventId, System.String arg1, System.Int32 arg2)
  - [Method] System.Void WriteEvent(System.Int32 eventId, System.String arg1, System.Int32 arg2, System.Int32 arg3)
  - [Method] System.Void WriteEvent(System.Int32 eventId, System.String arg1, System.Int64 arg2)
  - [Method] System.Void WriteEvent(System.Int32 eventId, System.String arg1, System.String arg2)
  - [Method] System.Void WriteEventWithRelatedActivityId(System.Int32 eventId, System.Guid relatedActivityId, System.Object[] args)
  - [Method] System.Void WriteEventWithRelatedActivityIdCore(System.Int32 eventId, System.Guid* relatedActivityId, System.Int32 eventDataCount, System.Diagnostics.Tracing.EventSource+EventData* data)

class System.Diagnostics.Tracing.EventSourceAttribute  [mscorlib.dll | kept 3/7, stripped 4]
  - [PropertyAccessor] System.String get_Guid()
  - [PropertyAccessor] System.String get_LocalizationResources()
  - [PropertyAccessor] System.Void set_LocalizationResources(System.String value)
  - [PropertyAccessor] System.String get_Name()

```

### `System.Drawing`（7 个类型）

```text
struct System.Drawing.Color  [System.Drawing.dll | kept 9/163, stripped 154]
  - [PropertyAccessor] static System.Drawing.Color get_AliceBlue()
  - [PropertyAccessor] static System.Drawing.Color get_AntiqueWhite()
  - [PropertyAccessor] static System.Drawing.Color get_Aqua()
  - [PropertyAccessor] static System.Drawing.Color get_Aquamarine()
  - [PropertyAccessor] static System.Drawing.Color get_Azure()
  - [PropertyAccessor] static System.Drawing.Color get_Beige()
  - [PropertyAccessor] static System.Drawing.Color get_Bisque()
  - [PropertyAccessor] static System.Drawing.Color get_Black()
  - [PropertyAccessor] static System.Drawing.Color get_BlanchedAlmond()
  - [PropertyAccessor] static System.Drawing.Color get_Blue()
  - [PropertyAccessor] static System.Drawing.Color get_BlueViolet()
  - [PropertyAccessor] static System.Drawing.Color get_Brown()
  - [PropertyAccessor] static System.Drawing.Color get_BurlyWood()
  - [PropertyAccessor] static System.Drawing.Color get_CadetBlue()
  - [PropertyAccessor] static System.Drawing.Color get_Chartreuse()
  - [PropertyAccessor] static System.Drawing.Color get_Chocolate()
  - [PropertyAccessor] static System.Drawing.Color get_Coral()
  - [PropertyAccessor] static System.Drawing.Color get_CornflowerBlue()
  - [PropertyAccessor] static System.Drawing.Color get_Cornsilk()
  - [PropertyAccessor] static System.Drawing.Color get_Crimson()
  - [PropertyAccessor] static System.Drawing.Color get_Cyan()
  - [PropertyAccessor] static System.Drawing.Color get_DarkBlue()
  - [PropertyAccessor] static System.Drawing.Color get_DarkCyan()
  - [PropertyAccessor] static System.Drawing.Color get_DarkGoldenrod()
  - [PropertyAccessor] static System.Drawing.Color get_DarkGray()
  - [PropertyAccessor] static System.Drawing.Color get_DarkGreen()
  - [PropertyAccessor] static System.Drawing.Color get_DarkKhaki()
  - [PropertyAccessor] static System.Drawing.Color get_DarkMagenta()
  - [PropertyAccessor] static System.Drawing.Color get_DarkOliveGreen()
  - [PropertyAccessor] static System.Drawing.Color get_DarkOrange()
  - [PropertyAccessor] static System.Drawing.Color get_DarkOrchid()
  - [PropertyAccessor] static System.Drawing.Color get_DarkRed()
  - [PropertyAccessor] static System.Drawing.Color get_DarkSalmon()
  - [PropertyAccessor] static System.Drawing.Color get_DarkSeaGreen()
  - [PropertyAccessor] static System.Drawing.Color get_DarkSlateBlue()
  - [PropertyAccessor] static System.Drawing.Color get_DarkSlateGray()
  - [PropertyAccessor] static System.Drawing.Color get_DarkTurquoise()
  - [PropertyAccessor] static System.Drawing.Color get_DarkViolet()
  - [PropertyAccessor] static System.Drawing.Color get_DeepPink()
  - [PropertyAccessor] static System.Drawing.Color get_DeepSkyBlue()
  - [PropertyAccessor] static System.Drawing.Color get_DimGray()
  - [PropertyAccessor] static System.Drawing.Color get_DodgerBlue()
  - [PropertyAccessor] static System.Drawing.Color get_Firebrick()
  - [PropertyAccessor] static System.Drawing.Color get_FloralWhite()
  - [PropertyAccessor] static System.Drawing.Color get_ForestGreen()
  - [PropertyAccessor] static System.Drawing.Color get_Fuchsia()
  - [PropertyAccessor] static System.Drawing.Color get_Gainsboro()
  - [PropertyAccessor] static System.Drawing.Color get_GhostWhite()
  - [PropertyAccessor] static System.Drawing.Color get_Gold()
  - [PropertyAccessor] static System.Drawing.Color get_Goldenrod()
  - [PropertyAccessor] static System.Drawing.Color get_Gray()
  - [PropertyAccessor] static System.Drawing.Color get_Green()
  - [PropertyAccessor] static System.Drawing.Color get_GreenYellow()
  - [PropertyAccessor] static System.Drawing.Color get_Honeydew()
  - [PropertyAccessor] static System.Drawing.Color get_HotPink()
  - [PropertyAccessor] static System.Drawing.Color get_IndianRed()
  - [PropertyAccessor] static System.Drawing.Color get_Indigo()
  - [PropertyAccessor] System.Boolean get_IsEmpty()
  - [PropertyAccessor] System.Boolean get_IsNamedColor()
  - [PropertyAccessor] static System.Drawing.Color get_Ivory()
  - [PropertyAccessor] static System.Drawing.Color get_Khaki()
  - [PropertyAccessor] static System.Drawing.Color get_Lavender()
  - [PropertyAccessor] static System.Drawing.Color get_LavenderBlush()
  - [PropertyAccessor] static System.Drawing.Color get_LawnGreen()
  - [PropertyAccessor] static System.Drawing.Color get_LemonChiffon()
  - [PropertyAccessor] static System.Drawing.Color get_LightBlue()
  - [PropertyAccessor] static System.Drawing.Color get_LightCoral()
  - [PropertyAccessor] static System.Drawing.Color get_LightCyan()
  - [PropertyAccessor] static System.Drawing.Color get_LightGoldenrodYellow()
  - [PropertyAccessor] static System.Drawing.Color get_LightGray()
  - [PropertyAccessor] static System.Drawing.Color get_LightGreen()
  - [PropertyAccessor] static System.Drawing.Color get_LightPink()
  - [PropertyAccessor] static System.Drawing.Color get_LightSalmon()
  - [PropertyAccessor] static System.Drawing.Color get_LightSeaGreen()
  - [PropertyAccessor] static System.Drawing.Color get_LightSkyBlue()
  - [PropertyAccessor] static System.Drawing.Color get_LightSlateGray()
  - [PropertyAccessor] static System.Drawing.Color get_LightSteelBlue()
  - [PropertyAccessor] static System.Drawing.Color get_LightYellow()
  - [PropertyAccessor] static System.Drawing.Color get_Lime()
  - [PropertyAccessor] static System.Drawing.Color get_LimeGreen()
  - [PropertyAccessor] static System.Drawing.Color get_Linen()
  - [PropertyAccessor] static System.Drawing.Color get_Magenta()
  - [PropertyAccessor] static System.Drawing.Color get_Maroon()
  - [PropertyAccessor] static System.Drawing.Color get_MediumAquamarine()
  - [PropertyAccessor] static System.Drawing.Color get_MediumBlue()
  - [PropertyAccessor] static System.Drawing.Color get_MediumOrchid()
  - [PropertyAccessor] static System.Drawing.Color get_MediumPurple()
  - [PropertyAccessor] static System.Drawing.Color get_MediumSeaGreen()
  - [PropertyAccessor] static System.Drawing.Color get_MediumSlateBlue()
  - [PropertyAccessor] static System.Drawing.Color get_MediumSpringGreen()
  - [PropertyAccessor] static System.Drawing.Color get_MediumTurquoise()
  - [PropertyAccessor] static System.Drawing.Color get_MediumVioletRed()
  - [PropertyAccessor] static System.Drawing.Color get_MidnightBlue()
  - [PropertyAccessor] static System.Drawing.Color get_MintCream()
  - [PropertyAccessor] static System.Drawing.Color get_MistyRose()
  - [PropertyAccessor] static System.Drawing.Color get_Moccasin()
  - [PropertyAccessor] static System.Drawing.Color get_NavajoWhite()
  - [PropertyAccessor] static System.Drawing.Color get_Navy()
  - [PropertyAccessor] static System.Drawing.Color get_OldLace()
  - [PropertyAccessor] static System.Drawing.Color get_Olive()
  - [PropertyAccessor] static System.Drawing.Color get_OliveDrab()
  - [PropertyAccessor] static System.Drawing.Color get_Orange()
  - [PropertyAccessor] static System.Drawing.Color get_OrangeRed()
  - [PropertyAccessor] static System.Drawing.Color get_Orchid()
  - [PropertyAccessor] static System.Drawing.Color get_PaleGoldenrod()
  - [PropertyAccessor] static System.Drawing.Color get_PaleGreen()
  - [PropertyAccessor] static System.Drawing.Color get_PaleTurquoise()
  - [PropertyAccessor] static System.Drawing.Color get_PaleVioletRed()
  - [PropertyAccessor] static System.Drawing.Color get_PapayaWhip()
  - [PropertyAccessor] static System.Drawing.Color get_PeachPuff()
  - [PropertyAccessor] static System.Drawing.Color get_Peru()
  - [PropertyAccessor] static System.Drawing.Color get_Pink()
  - [PropertyAccessor] static System.Drawing.Color get_Plum()
  - [PropertyAccessor] static System.Drawing.Color get_PowderBlue()
  - [PropertyAccessor] static System.Drawing.Color get_Purple()
  - [PropertyAccessor] static System.Drawing.Color get_Red()
  - [PropertyAccessor] static System.Drawing.Color get_RosyBrown()
  - [PropertyAccessor] static System.Drawing.Color get_RoyalBlue()
  - [PropertyAccessor] static System.Drawing.Color get_SaddleBrown()
  - [PropertyAccessor] static System.Drawing.Color get_Salmon()
  - [PropertyAccessor] static System.Drawing.Color get_SandyBrown()
  - [PropertyAccessor] static System.Drawing.Color get_SeaGreen()
  - [PropertyAccessor] static System.Drawing.Color get_SeaShell()
  - [PropertyAccessor] static System.Drawing.Color get_Sienna()
  - [PropertyAccessor] static System.Drawing.Color get_Silver()
  - [PropertyAccessor] static System.Drawing.Color get_SkyBlue()
  - [PropertyAccessor] static System.Drawing.Color get_SlateBlue()
  - [PropertyAccessor] static System.Drawing.Color get_SlateGray()
  - [PropertyAccessor] static System.Drawing.Color get_Snow()
  - [PropertyAccessor] static System.Drawing.Color get_SpringGreen()
  - [PropertyAccessor] static System.Drawing.Color get_SteelBlue()
  - [PropertyAccessor] static System.Drawing.Color get_Tan()
  - [PropertyAccessor] static System.Drawing.Color get_Teal()
  - [PropertyAccessor] static System.Drawing.Color get_Thistle()
  - [PropertyAccessor] static System.Drawing.Color get_Tomato()
  - [PropertyAccessor] static System.Drawing.Color get_Transparent()
  - [PropertyAccessor] static System.Drawing.Color get_Turquoise()
  - [PropertyAccessor] static System.Drawing.Color get_Violet()
  - [PropertyAccessor] static System.Drawing.Color get_Wheat()
  - [PropertyAccessor] static System.Drawing.Color get_White()
  - [PropertyAccessor] static System.Drawing.Color get_WhiteSmoke()
  - [PropertyAccessor] static System.Drawing.Color get_Yellow()
  - [PropertyAccessor] static System.Drawing.Color get_YellowGreen()
  - [Method] static System.Drawing.Color FromArgb(System.Int32 argb)
  - [Method] static System.Drawing.Color FromArgb(System.Int32 alpha, System.Drawing.Color baseColor)
  - [Method] static System.Drawing.Color FromArgb(System.Int32 red, System.Int32 green, System.Int32 blue)
  - [Method] static System.Drawing.Color FromArgb(System.Int32 alpha, System.Int32 red, System.Int32 green, System.Int32 blue)
  - [Method] static System.Drawing.Color FromName(System.String name)
  - [Method] System.Single GetBrightness()
  - [Method] System.Single GetHue()
  - [Method] System.Single GetSaturation()
  - [Method] static System.Boolean op_Inequality(System.Drawing.Color left, System.Drawing.Color right)
  - [Method] System.Int32 ToArgb()
  - [Field] static System.Drawing.Color Empty

struct System.Drawing.Point  [System.Drawing.dll | kept 6/25, stripped 19]
  - [Ctor] .ctor(System.Drawing.Size sz)
  - [Ctor] .ctor(System.Int32 dw)
  - [Ctor] .ctor(System.Int32 x, System.Int32 y)
  - [PropertyAccessor] System.Boolean get_IsEmpty()
  - [PropertyAccessor] System.Void set_X(System.Int32 value)
  - [PropertyAccessor] System.Void set_Y(System.Int32 value)
  - [Method] static System.Drawing.Point Add(System.Drawing.Point pt, System.Drawing.Size sz)
  - [Method] static System.Drawing.Point Ceiling(System.Drawing.PointF value)
  - [Method] System.Void Offset(System.Drawing.Point p)
  - [Method] System.Void Offset(System.Int32 dx, System.Int32 dy)
  - [Method] static System.Drawing.Point op_Addition(System.Drawing.Point pt, System.Drawing.Size sz)
  - [Method] static System.Drawing.Size op_Explicit(System.Drawing.Point p)
  - [Method] static System.Drawing.PointF op_Implicit(System.Drawing.Point p)
  - [Method] static System.Boolean op_Inequality(System.Drawing.Point left, System.Drawing.Point right)
  - [Method] static System.Drawing.Point op_Subtraction(System.Drawing.Point pt, System.Drawing.Size sz)
  - [Method] static System.Drawing.Point Round(System.Drawing.PointF value)
  - [Method] static System.Drawing.Point Subtract(System.Drawing.Point pt, System.Drawing.Size sz)
  - [Method] static System.Drawing.Point Truncate(System.Drawing.PointF value)
  - [Field] static System.Drawing.Point Empty

struct System.Drawing.PointF  [System.Drawing.dll | kept 6/20, stripped 14]
  - [Ctor] .ctor(System.Single x, System.Single y)
  - [PropertyAccessor] System.Boolean get_IsEmpty()
  - [PropertyAccessor] System.Void set_X(System.Single value)
  - [PropertyAccessor] System.Void set_Y(System.Single value)
  - [Method] static System.Drawing.PointF Add(System.Drawing.PointF pt, System.Drawing.Size sz)
  - [Method] static System.Drawing.PointF Add(System.Drawing.PointF pt, System.Drawing.SizeF sz)
  - [Method] static System.Drawing.PointF op_Addition(System.Drawing.PointF pt, System.Drawing.Size sz)
  - [Method] static System.Drawing.PointF op_Addition(System.Drawing.PointF pt, System.Drawing.SizeF sz)
  - [Method] static System.Boolean op_Inequality(System.Drawing.PointF left, System.Drawing.PointF right)
  - [Method] static System.Drawing.PointF op_Subtraction(System.Drawing.PointF pt, System.Drawing.Size sz)
  - [Method] static System.Drawing.PointF op_Subtraction(System.Drawing.PointF pt, System.Drawing.SizeF sz)
  - [Method] static System.Drawing.PointF Subtract(System.Drawing.PointF pt, System.Drawing.Size sz)
  - [Method] static System.Drawing.PointF Subtract(System.Drawing.PointF pt, System.Drawing.SizeF sz)
  - [Field] static System.Drawing.PointF Empty

struct System.Drawing.Rectangle  [System.Drawing.dll | kept 8/41, stripped 33]
  - [Ctor] .ctor(System.Drawing.Point location, System.Drawing.Size size)
  - [Ctor] .ctor(System.Int32 x, System.Int32 y, System.Int32 width, System.Int32 height)
  - [PropertyAccessor] System.Int32 get_Bottom()
  - [PropertyAccessor] System.Void set_Height(System.Int32 value)
  - [PropertyAccessor] System.Boolean get_IsEmpty()
  - [PropertyAccessor] System.Int32 get_Left()
  - [PropertyAccessor] System.Drawing.Point get_Location()
  - [PropertyAccessor] System.Void set_Location(System.Drawing.Point value)
  - [PropertyAccessor] System.Int32 get_Right()
  - [PropertyAccessor] System.Drawing.Size get_Size()
  - [PropertyAccessor] System.Void set_Size(System.Drawing.Size value)
  - [PropertyAccessor] System.Int32 get_Top()
  - [PropertyAccessor] System.Void set_Width(System.Int32 value)
  - [PropertyAccessor] System.Void set_X(System.Int32 value)
  - [PropertyAccessor] System.Void set_Y(System.Int32 value)
  - [Method] static System.Drawing.Rectangle Ceiling(System.Drawing.RectangleF value)
  - [Method] System.Boolean Contains(System.Drawing.Point pt)
  - [Method] System.Boolean Contains(System.Drawing.Rectangle rect)
  - [Method] System.Boolean Contains(System.Int32 x, System.Int32 y)
  - [Method] static System.Drawing.Rectangle FromLTRB(System.Int32 left, System.Int32 top, System.Int32 right, System.Int32 bottom)
  - [Method] static System.Drawing.Rectangle Inflate(System.Drawing.Rectangle rect, System.Int32 x, System.Int32 y)
  - [Method] System.Void Inflate(System.Drawing.Size size)
  - [Method] System.Void Inflate(System.Int32 width, System.Int32 height)
  - [Method] System.Void Intersect(System.Drawing.Rectangle rect)
  - [Method] static System.Drawing.Rectangle Intersect(System.Drawing.Rectangle a, System.Drawing.Rectangle b)
  - [Method] System.Boolean IntersectsWith(System.Drawing.Rectangle rect)
  - [Method] System.Void Offset(System.Drawing.Point pos)
  - [Method] System.Void Offset(System.Int32 x, System.Int32 y)
  - [Method] static System.Boolean op_Inequality(System.Drawing.Rectangle left, System.Drawing.Rectangle right)
  - [Method] static System.Drawing.Rectangle Round(System.Drawing.RectangleF value)
  - [Method] static System.Drawing.Rectangle Truncate(System.Drawing.RectangleF value)
  - [Method] static System.Drawing.Rectangle Union(System.Drawing.Rectangle a, System.Drawing.Rectangle b)
  - [Field] static System.Drawing.Rectangle Empty

struct System.Drawing.RectangleF  [System.Drawing.dll | kept 8/39, stripped 31]
  - [Ctor] .ctor(System.Drawing.PointF location, System.Drawing.SizeF size)
  - [Ctor] .ctor(System.Single x, System.Single y, System.Single width, System.Single height)
  - [PropertyAccessor] System.Single get_Bottom()
  - [PropertyAccessor] System.Void set_Height(System.Single value)
  - [PropertyAccessor] System.Boolean get_IsEmpty()
  - [PropertyAccessor] System.Single get_Left()
  - [PropertyAccessor] System.Drawing.PointF get_Location()
  - [PropertyAccessor] System.Void set_Location(System.Drawing.PointF value)
  - [PropertyAccessor] System.Single get_Right()
  - [PropertyAccessor] System.Drawing.SizeF get_Size()
  - [PropertyAccessor] System.Void set_Size(System.Drawing.SizeF value)
  - [PropertyAccessor] System.Single get_Top()
  - [PropertyAccessor] System.Void set_Width(System.Single value)
  - [PropertyAccessor] System.Void set_X(System.Single value)
  - [PropertyAccessor] System.Void set_Y(System.Single value)
  - [Method] System.Boolean Contains(System.Drawing.PointF pt)
  - [Method] System.Boolean Contains(System.Drawing.RectangleF rect)
  - [Method] System.Boolean Contains(System.Single x, System.Single y)
  - [Method] static System.Drawing.RectangleF FromLTRB(System.Single left, System.Single top, System.Single right, System.Single bottom)
  - [Method] static System.Drawing.RectangleF Inflate(System.Drawing.RectangleF rect, System.Single x, System.Single y)
  - [Method] System.Void Inflate(System.Drawing.SizeF size)
  - [Method] System.Void Inflate(System.Single x, System.Single y)
  - [Method] System.Void Intersect(System.Drawing.RectangleF rect)
  - [Method] static System.Drawing.RectangleF Intersect(System.Drawing.RectangleF a, System.Drawing.RectangleF b)
  - [Method] System.Boolean IntersectsWith(System.Drawing.RectangleF rect)
  - [Method] System.Void Offset(System.Drawing.PointF pos)
  - [Method] System.Void Offset(System.Single x, System.Single y)
  - [Method] static System.Drawing.RectangleF op_Implicit(System.Drawing.Rectangle r)
  - [Method] static System.Boolean op_Inequality(System.Drawing.RectangleF left, System.Drawing.RectangleF right)
  - [Method] static System.Drawing.RectangleF Union(System.Drawing.RectangleF a, System.Drawing.RectangleF b)
  - [Field] static System.Drawing.RectangleF Empty

struct System.Drawing.Size  [System.Drawing.dll | kept 6/22, stripped 16]
  - [Ctor] .ctor(System.Drawing.Point pt)
  - [Ctor] .ctor(System.Int32 width, System.Int32 height)
  - [PropertyAccessor] System.Void set_Height(System.Int32 value)
  - [PropertyAccessor] System.Boolean get_IsEmpty()
  - [PropertyAccessor] System.Void set_Width(System.Int32 value)
  - [Method] static System.Drawing.Size Add(System.Drawing.Size sz1, System.Drawing.Size sz2)
  - [Method] static System.Drawing.Size Ceiling(System.Drawing.SizeF value)
  - [Method] static System.Drawing.Size op_Addition(System.Drawing.Size sz1, System.Drawing.Size sz2)
  - [Method] static System.Drawing.Point op_Explicit(System.Drawing.Size size)
  - [Method] static System.Drawing.SizeF op_Implicit(System.Drawing.Size p)
  - [Method] static System.Boolean op_Inequality(System.Drawing.Size sz1, System.Drawing.Size sz2)
  - [Method] static System.Drawing.Size op_Subtraction(System.Drawing.Size sz1, System.Drawing.Size sz2)
  - [Method] static System.Drawing.Size Round(System.Drawing.SizeF value)
  - [Method] static System.Drawing.Size Subtract(System.Drawing.Size sz1, System.Drawing.Size sz2)
  - [Method] static System.Drawing.Size Truncate(System.Drawing.SizeF value)
  - [Field] static System.Drawing.Size Empty

struct System.Drawing.SizeF  [System.Drawing.dll | kept 6/21, stripped 15]
  - [Ctor] .ctor(System.Drawing.PointF pt)
  - [Ctor] .ctor(System.Drawing.SizeF size)
  - [Ctor] .ctor(System.Single width, System.Single height)
  - [PropertyAccessor] System.Void set_Height(System.Single value)
  - [PropertyAccessor] System.Boolean get_IsEmpty()
  - [PropertyAccessor] System.Void set_Width(System.Single value)
  - [Method] static System.Drawing.SizeF Add(System.Drawing.SizeF sz1, System.Drawing.SizeF sz2)
  - [Method] static System.Drawing.SizeF op_Addition(System.Drawing.SizeF sz1, System.Drawing.SizeF sz2)
  - [Method] static System.Drawing.PointF op_Explicit(System.Drawing.SizeF size)
  - [Method] static System.Boolean op_Inequality(System.Drawing.SizeF sz1, System.Drawing.SizeF sz2)
  - [Method] static System.Drawing.SizeF op_Subtraction(System.Drawing.SizeF sz1, System.Drawing.SizeF sz2)
  - [Method] static System.Drawing.SizeF Subtract(System.Drawing.SizeF sz1, System.Drawing.SizeF sz2)
  - [Method] System.Drawing.PointF ToPointF()
  - [Method] System.Drawing.Size ToSize()
  - [Field] static System.Drawing.SizeF Empty

```

### `System.Dynamic`（12 个类型）

```text
class System.Dynamic.BinaryOperationBinder  [System.Core.dll | kept 5/6, stripped 1]
  - [Ctor] .ctor(System.Linq.Expressions.ExpressionType operation)

class System.Dynamic.BindingRestrictions  [System.Core.dll | kept 5/7, stripped 2]
  - [Method] static System.Dynamic.BindingRestrictions Combine(System.Collections.Generic.IList`1<System.Dynamic.DynamicMetaObject> contributingObjects)
  - [Method] static System.Dynamic.BindingRestrictions GetExpressionRestriction(System.Linq.Expressions.Expression expression)

class System.Dynamic.ConvertBinder  [System.Core.dll | kept 5/7, stripped 2]
  - [Ctor] .ctor(System.Type type, System.Boolean explicit)
  - [PropertyAccessor] System.Boolean get_Explicit()

class System.Dynamic.CreateInstanceBinder  [System.Core.dll | kept 4/6, stripped 2]
  - [Ctor] .ctor(System.Dynamic.CallInfo callInfo)
  - [PropertyAccessor] System.Dynamic.CallInfo get_CallInfo()

class System.Dynamic.DeleteIndexBinder  [System.Core.dll | kept 4/6, stripped 2]
  - [Ctor] .ctor(System.Dynamic.CallInfo callInfo)
  - [PropertyAccessor] System.Dynamic.CallInfo get_CallInfo()

class System.Dynamic.DeleteMemberBinder  [System.Core.dll | kept 6/7, stripped 1]
  - [Ctor] .ctor(System.String name, System.Boolean ignoreCase)

class System.Dynamic.DynamicMetaObjectBinder  [System.Core.dll | kept 5/7, stripped 2]
  - [Method] System.Dynamic.DynamicMetaObject Defer(System.Dynamic.DynamicMetaObject target, System.Dynamic.DynamicMetaObject[] args)
  - [Method] System.Dynamic.DynamicMetaObject Defer(System.Dynamic.DynamicMetaObject[] args)

class System.Dynamic.GetIndexBinder  [System.Core.dll | kept 4/6, stripped 2]
  - [Ctor] .ctor(System.Dynamic.CallInfo callInfo)
  - [PropertyAccessor] System.Dynamic.CallInfo get_CallInfo()

class System.Dynamic.InvokeBinder  [System.Core.dll | kept 4/6, stripped 2]
  - [Ctor] .ctor(System.Dynamic.CallInfo callInfo)
  - [PropertyAccessor] System.Dynamic.CallInfo get_CallInfo()

class System.Dynamic.InvokeMemberBinder  [System.Core.dll | kept 7/9, stripped 2]
  - [Ctor] .ctor(System.String name, System.Boolean ignoreCase, System.Dynamic.CallInfo callInfo)
  - [PropertyAccessor] System.Dynamic.CallInfo get_CallInfo()

class System.Dynamic.SetIndexBinder  [System.Core.dll | kept 4/6, stripped 2]
  - [Ctor] .ctor(System.Dynamic.CallInfo callInfo)
  - [PropertyAccessor] System.Dynamic.CallInfo get_CallInfo()

class System.Dynamic.UnaryOperationBinder  [System.Core.dll | kept 4/6, stripped 2]
  - [Ctor] .ctor(System.Linq.Expressions.ExpressionType operation)
  - [PropertyAccessor] System.Linq.Expressions.ExpressionType get_Operation()

```

### `System.Globalization`（15 个类型）

```text
class System.Globalization.Calendar  [mscorlib.dll | kept 23/48, stripped 25]
  - [PropertyAccessor] System.Globalization.CalendarAlgorithmType get_AlgorithmType()
  - [PropertyAccessor] System.Int32 get_DaysInYearBeforeMinSupportedYear()
  - [Method] System.DateTime AddDays(System.DateTime time, System.Int32 days)
  - [Method] System.DateTime AddHours(System.DateTime time, System.Int32 hours)
  - [Method] System.DateTime AddMilliseconds(System.DateTime time, System.Double milliseconds)
  - [Method] System.DateTime AddMinutes(System.DateTime time, System.Int32 minutes)
  - [Method] System.DateTime AddMonths(System.DateTime time, System.Int32 months)
  - [Method] System.DateTime AddSeconds(System.DateTime time, System.Int32 seconds)
  - [Method] System.DateTime AddWeeks(System.DateTime time, System.Int32 weeks)
  - [Method] System.DateTime AddYears(System.DateTime time, System.Int32 years)
  - [Method] System.Int32 GetDayOfYear(System.DateTime time)
  - [Method] System.Int32 GetDaysInMonth(System.Int32 year, System.Int32 month)
  - [Method] System.Int32 GetDaysInYear(System.Int32 year)
  - [Method] System.Int32 GetHour(System.DateTime time)
  - [Method] System.Int32 GetLeapMonth(System.Int32 year)
  - [Method] System.Int32 GetLeapMonth(System.Int32 year, System.Int32 era)
  - [Method] System.Double GetMilliseconds(System.DateTime time)
  - [Method] System.Int32 GetMinute(System.DateTime time)
  - [Method] System.Int32 GetMonthsInYear(System.Int32 year)
  - [Method] System.Int32 GetSecond(System.DateTime time)
  - [Method] System.Int32 GetWeekOfYear(System.DateTime time, System.Globalization.CalendarWeekRule rule, System.DayOfWeek firstDayOfWeek)
  - [Method] System.Boolean IsLeapDay(System.Int32 year, System.Int32 month, System.Int32 day)
  - [Method] System.Boolean IsLeapDay(System.Int32 year, System.Int32 month, System.Int32 day, System.Int32 era)
  - [Method] System.Boolean IsLeapMonth(System.Int32 year, System.Int32 month)
  - [Method] System.Boolean IsLeapMonth(System.Int32 year, System.Int32 month, System.Int32 era)

class System.Globalization.CharUnicodeInfo  [mscorlib.dll | kept 4/8, stripped 4]
  - [Method] static System.Int32 GetDecimalDigitValue(System.Char ch)
  - [Method] static System.Int32 GetDecimalDigitValue(System.String s, System.Int32 index)
  - [Method] static System.Int32 GetDigitValue(System.Char ch)
  - [Method] static System.Int32 GetDigitValue(System.String s, System.Int32 index)

class System.Globalization.CompareInfo  [mscorlib.dll | kept 17/49, stripped 32]
  - [PropertyAccessor] System.Int32 get_LCID()
  - [PropertyAccessor] System.Globalization.SortVersion get_Version()
  - [Method] System.Int32 Compare(System.String string1, System.Int32 offset1, System.Int32 length1, System.String string2, System.Int32 offset2, System.Int32 length2)
  - [Method] System.Int32 Compare(System.String string1, System.Int32 offset1, System.String string2, System.Int32 offset2)
  - [Method] System.Int32 Compare(System.String string1, System.Int32 offset1, System.String string2, System.Int32 offset2, System.Globalization.CompareOptions options)
  - [Method] static System.Globalization.CompareInfo GetCompareInfo(System.Int32 culture)
  - [Method] static System.Globalization.CompareInfo GetCompareInfo(System.Int32 culture, System.Reflection.Assembly assembly)
  - [Method] static System.Globalization.CompareInfo GetCompareInfo(System.String name, System.Reflection.Assembly assembly)
  - [Method] System.Globalization.SortKey GetSortKey(System.String source)
  - [Method] System.Int32 IndexOf(System.String source, System.Char value)
  - [Method] System.Int32 IndexOf(System.String source, System.Char value, System.Int32 startIndex)
  - [Method] System.Int32 IndexOf(System.String source, System.Char value, System.Int32 startIndex, System.Globalization.CompareOptions options)
  - [Method] System.Int32 IndexOf(System.String source, System.Char value, System.Int32 startIndex, System.Int32 count)
  - [Method] System.Int32 IndexOf(System.String source, System.String value)
  - [Method] System.Int32 IndexOf(System.String source, System.String value, System.Int32 startIndex)
  - [Method] System.Int32 IndexOf(System.String source, System.String value, System.Int32 startIndex, System.Globalization.CompareOptions options)
  - [Method] System.Int32 IndexOf(System.String source, System.String value, System.Int32 startIndex, System.Int32 count)
  - [Method] System.Boolean IsPrefix(System.String source, System.String prefix)
  - [Method] static System.Boolean IsSortable(System.Char ch)
  - [Method] static System.Boolean IsSortable(System.String text)
  - [Method] System.Boolean IsSuffix(System.String source, System.String suffix)
  - [Method] System.Int32 LastIndexOf(System.String source, System.Char value)
  - [Method] System.Int32 LastIndexOf(System.String source, System.Char value, System.Globalization.CompareOptions options)
  - [Method] System.Int32 LastIndexOf(System.String source, System.Char value, System.Int32 startIndex)
  - [Method] System.Int32 LastIndexOf(System.String source, System.Char value, System.Int32 startIndex, System.Globalization.CompareOptions options)
  - [Method] System.Int32 LastIndexOf(System.String source, System.Char value, System.Int32 startIndex, System.Int32 count)
  - [Method] System.Int32 LastIndexOf(System.String source, System.Char value, System.Int32 startIndex, System.Int32 count, System.Globalization.CompareOptions options)
  - [Method] System.Int32 LastIndexOf(System.String source, System.String value)
  - [Method] System.Int32 LastIndexOf(System.String source, System.String value, System.Globalization.CompareOptions options)
  - [Method] System.Int32 LastIndexOf(System.String source, System.String value, System.Int32 startIndex)
  - [Method] System.Int32 LastIndexOf(System.String source, System.String value, System.Int32 startIndex, System.Globalization.CompareOptions options)
  - [Method] System.Int32 LastIndexOf(System.String source, System.String value, System.Int32 startIndex, System.Int32 count)

class System.Globalization.CultureNotFoundException  [mscorlib.dll | kept 7/13, stripped 6]
  - [Ctor] .ctor(System.String message)
  - [Ctor] .ctor(System.String message, System.Exception innerException)
  - [Ctor] .ctor(System.String message, System.Int32 invalidCultureId, System.Exception innerException)
  - [Ctor] .ctor(System.String paramName, System.Int32 invalidCultureId, System.String message)
  - [Ctor] .ctor(System.String message, System.String invalidCultureName, System.Exception innerException)
  - [Ctor] .ctor(System.String paramName, System.String invalidCultureName, System.String message)

class System.Globalization.DateTimeFormatInfo  [mscorlib.dll | kept 36/65, stripped 29]
  - [PropertyAccessor] System.Void set_AbbreviatedDayNames(System.String[] value)
  - [PropertyAccessor] System.String[] get_AbbreviatedMonthGenitiveNames()
  - [PropertyAccessor] System.Void set_AbbreviatedMonthGenitiveNames(System.String[] value)
  - [PropertyAccessor] System.Void set_AbbreviatedMonthNames(System.String[] value)
  - [PropertyAccessor] System.Void set_AMDesignator(System.String value)
  - [PropertyAccessor] System.Globalization.CalendarWeekRule get_CalendarWeekRule()
  - [PropertyAccessor] System.Void set_CalendarWeekRule(System.Globalization.CalendarWeekRule value)
  - [PropertyAccessor] System.Void set_DateSeparator(System.String value)
  - [PropertyAccessor] System.Void set_DayNames(System.String[] value)
  - [PropertyAccessor] System.DayOfWeek get_FirstDayOfWeek()
  - [PropertyAccessor] System.Void set_FirstDayOfWeek(System.DayOfWeek value)
  - [PropertyAccessor] System.Void set_FullDateTimePattern(System.String value)
  - [PropertyAccessor] System.Void set_LongDatePattern(System.String value)
  - [PropertyAccessor] System.Void set_LongTimePattern(System.String value)
  - [PropertyAccessor] System.Void set_MonthDayPattern(System.String value)
  - [PropertyAccessor] System.Void set_MonthGenitiveNames(System.String[] value)
  - [PropertyAccessor] System.Void set_MonthNames(System.String[] value)
  - [PropertyAccessor] System.String get_NativeCalendarName()
  - [PropertyAccessor] System.Void set_PMDesignator(System.String value)
  - [PropertyAccessor] System.Void set_ShortDatePattern(System.String value)
  - [PropertyAccessor] System.String[] get_ShortestDayNames()
  - [PropertyAccessor] System.Void set_ShortestDayNames(System.String[] value)
  - [PropertyAccessor] System.Void set_ShortTimePattern(System.String value)
  - [PropertyAccessor] System.Void set_TimeSeparator(System.String value)
  - [PropertyAccessor] System.Void set_YearMonthPattern(System.String value)
  - [Method] System.String[] GetAllDateTimePatterns()
  - [Method] System.Int32 GetEra(System.String eraName)
  - [Method] System.String GetShortestDayName(System.DayOfWeek dayOfWeek)
  - [Method] System.Void SetAllDateTimePatterns(System.String[] patterns, System.Char format)

class System.Globalization.GregorianCalendar  [mscorlib.dll | kept 18/28, stripped 10]
  - [PropertyAccessor] System.Globalization.CalendarAlgorithmType get_AlgorithmType()
  - [PropertyAccessor] System.Globalization.GregorianCalendarTypes get_CalendarType()
  - [PropertyAccessor] System.Void set_CalendarType(System.Globalization.GregorianCalendarTypes value)
  - [Method] System.DateTime AddMonths(System.DateTime time, System.Int32 months)
  - [Method] System.DateTime AddYears(System.DateTime time, System.Int32 years)
  - [Method] System.Int32 GetDayOfYear(System.DateTime time)
  - [Method] System.Int32 GetLeapMonth(System.Int32 year, System.Int32 era)
  - [Method] System.Boolean IsLeapDay(System.Int32 year, System.Int32 month, System.Int32 day, System.Int32 era)
  - [Method] System.Boolean IsLeapMonth(System.Int32 year, System.Int32 month, System.Int32 era)
  - [ConstField] const System.Int32 ADEra

class System.Globalization.HijriCalendar  [mscorlib.dll | kept 19/28, stripped 9]
  - [PropertyAccessor] System.Globalization.CalendarAlgorithmType get_AlgorithmType()
  - [PropertyAccessor] System.Int32 get_DaysInYearBeforeMinSupportedYear()
  - [PropertyAccessor] System.Void set_HijriAdjustment(System.Int32 value)
  - [Method] System.DateTime AddMonths(System.DateTime time, System.Int32 months)
  - [Method] System.DateTime AddYears(System.DateTime time, System.Int32 years)
  - [Method] System.Int32 GetDayOfYear(System.DateTime time)
  - [Method] System.Int32 GetLeapMonth(System.Int32 year, System.Int32 era)
  - [Method] System.Boolean IsLeapDay(System.Int32 year, System.Int32 month, System.Int32 day, System.Int32 era)
  - [Method] System.Boolean IsLeapMonth(System.Int32 year, System.Int32 month, System.Int32 era)

class System.Globalization.IdnMapping  [mscorlib.dll | kept 7/13, stripped 6]
  - [PropertyAccessor] System.Boolean get_AllowUnassigned()
  - [PropertyAccessor] System.Void set_AllowUnassigned(System.Boolean value)
  - [PropertyAccessor] System.Boolean get_UseStd3AsciiRules()
  - [PropertyAccessor] System.Void set_UseStd3AsciiRules(System.Boolean value)
  - [Method] System.String GetAscii(System.String unicode, System.Int32 index)
  - [Method] System.String GetUnicode(System.String ascii, System.Int32 index)

class System.Globalization.JapaneseCalendar  [mscorlib.dll | kept 17/25, stripped 8]
  - [PropertyAccessor] System.Globalization.CalendarAlgorithmType get_AlgorithmType()
  - [Method] System.DateTime AddMonths(System.DateTime time, System.Int32 months)
  - [Method] System.DateTime AddYears(System.DateTime time, System.Int32 years)
  - [Method] System.Int32 GetDayOfYear(System.DateTime time)
  - [Method] System.Int32 GetLeapMonth(System.Int32 year, System.Int32 era)
  - [Method] System.Int32 GetWeekOfYear(System.DateTime time, System.Globalization.CalendarWeekRule rule, System.DayOfWeek firstDayOfWeek)
  - [Method] System.Boolean IsLeapDay(System.Int32 year, System.Int32 month, System.Int32 day, System.Int32 era)
  - [Method] System.Boolean IsLeapMonth(System.Int32 year, System.Int32 month, System.Int32 era)

class System.Globalization.NumberFormatInfo  [mscorlib.dll | kept 34/62, stripped 28]
  - [PropertyAccessor] System.Void set_CurrencyDecimalDigits(System.Int32 value)
  - [PropertyAccessor] System.Void set_CurrencyDecimalSeparator(System.String value)
  - [PropertyAccessor] System.Void set_CurrencyGroupSeparator(System.String value)
  - [PropertyAccessor] System.Void set_CurrencyGroupSizes(System.Int32[] value)
  - [PropertyAccessor] System.Void set_CurrencyNegativePattern(System.Int32 value)
  - [PropertyAccessor] System.Void set_CurrencyPositivePattern(System.Int32 value)
  - [PropertyAccessor] System.Void set_CurrencySymbol(System.String value)
  - [PropertyAccessor] System.Globalization.DigitShapes get_DigitSubstitution()
  - [PropertyAccessor] System.Void set_DigitSubstitution(System.Globalization.DigitShapes value)
  - [PropertyAccessor] System.String[] get_NativeDigits()
  - [PropertyAccessor] System.Void set_NativeDigits(System.String[] value)
  - [PropertyAccessor] System.Void set_NegativeInfinitySymbol(System.String value)
  - [PropertyAccessor] System.Void set_NegativeSign(System.String value)
  - [PropertyAccessor] System.Void set_NumberDecimalDigits(System.Int32 value)
  - [PropertyAccessor] System.Void set_NumberDecimalSeparator(System.String value)
  - [PropertyAccessor] System.Void set_NumberGroupSeparator(System.String value)
  - [PropertyAccessor] System.Void set_NumberGroupSizes(System.Int32[] value)
  - [PropertyAccessor] System.Void set_NumberNegativePattern(System.Int32 value)
  - [PropertyAccessor] System.Void set_PercentDecimalDigits(System.Int32 value)
  - [PropertyAccessor] System.Void set_PercentDecimalSeparator(System.String value)
  - [PropertyAccessor] System.Void set_PercentGroupSeparator(System.String value)
  - [PropertyAccessor] System.Void set_PercentGroupSizes(System.Int32[] value)
  - [PropertyAccessor] System.Void set_PercentNegativePattern(System.Int32 value)
  - [PropertyAccessor] System.Void set_PercentPositivePattern(System.Int32 value)
  - [PropertyAccessor] System.Void set_PercentSymbol(System.String value)
  - [PropertyAccessor] System.Void set_PerMilleSymbol(System.String value)
  - [PropertyAccessor] System.Void set_PositiveInfinitySymbol(System.String value)
  - [PropertyAccessor] System.Void set_PositiveSign(System.String value)

class System.Globalization.SortVersion  [mscorlib.dll | kept 5/8, stripped 3]
  - [Ctor] .ctor(System.Int32 fullVersion, System.Guid sortId)
  - [PropertyAccessor] System.Int32 get_FullVersion()
  - [PropertyAccessor] System.Guid get_SortId()

class System.Globalization.TaiwanCalendar  [mscorlib.dll | kept 17/25, stripped 8]
  - [PropertyAccessor] System.Globalization.CalendarAlgorithmType get_AlgorithmType()
  - [Method] System.DateTime AddMonths(System.DateTime time, System.Int32 months)
  - [Method] System.DateTime AddYears(System.DateTime time, System.Int32 years)
  - [Method] System.Int32 GetDayOfYear(System.DateTime time)
  - [Method] System.Int32 GetLeapMonth(System.Int32 year, System.Int32 era)
  - [Method] System.Int32 GetWeekOfYear(System.DateTime time, System.Globalization.CalendarWeekRule rule, System.DayOfWeek firstDayOfWeek)
  - [Method] System.Boolean IsLeapDay(System.Int32 year, System.Int32 month, System.Int32 day, System.Int32 era)
  - [Method] System.Boolean IsLeapMonth(System.Int32 year, System.Int32 month, System.Int32 era)

class System.Globalization.TextInfo  [mscorlib.dll | kept 11/20, stripped 9]
  - [PropertyAccessor] System.Int32 get_ANSICodePage()
  - [PropertyAccessor] System.Int32 get_EBCDICCodePage()
  - [PropertyAccessor] System.Boolean get_IsRightToLeft()
  - [PropertyAccessor] System.Int32 get_LCID()
  - [PropertyAccessor] System.String get_ListSeparator()
  - [PropertyAccessor] System.Void set_ListSeparator(System.String value)
  - [PropertyAccessor] System.Int32 get_MacCodePage()
  - [PropertyAccessor] System.Int32 get_OEMCodePage()
  - [Method] System.String ToTitleCase(System.String str)

class System.Globalization.ThaiBuddhistCalendar  [mscorlib.dll | kept 17/26, stripped 9]
  - [PropertyAccessor] System.Globalization.CalendarAlgorithmType get_AlgorithmType()
  - [Method] System.DateTime AddMonths(System.DateTime time, System.Int32 months)
  - [Method] System.DateTime AddYears(System.DateTime time, System.Int32 years)
  - [Method] System.Int32 GetDayOfYear(System.DateTime time)
  - [Method] System.Int32 GetLeapMonth(System.Int32 year, System.Int32 era)
  - [Method] System.Int32 GetWeekOfYear(System.DateTime time, System.Globalization.CalendarWeekRule rule, System.DayOfWeek firstDayOfWeek)
  - [Method] System.Boolean IsLeapDay(System.Int32 year, System.Int32 month, System.Int32 day, System.Int32 era)
  - [Method] System.Boolean IsLeapMonth(System.Int32 year, System.Int32 month, System.Int32 era)
  - [ConstField] const System.Int32 ThaiBuddhistEra

class System.Globalization.UmAlQuraCalendar  [mscorlib.dll | kept 17/26, stripped 9]
  - [PropertyAccessor] System.Globalization.CalendarAlgorithmType get_AlgorithmType()
  - [PropertyAccessor] System.Int32 get_DaysInYearBeforeMinSupportedYear()
  - [Method] System.DateTime AddMonths(System.DateTime time, System.Int32 months)
  - [Method] System.DateTime AddYears(System.DateTime time, System.Int32 years)
  - [Method] System.Int32 GetDayOfYear(System.DateTime time)
  - [Method] System.Int32 GetLeapMonth(System.Int32 year, System.Int32 era)
  - [Method] System.Boolean IsLeapDay(System.Int32 year, System.Int32 month, System.Int32 day, System.Int32 era)
  - [Method] System.Boolean IsLeapMonth(System.Int32 year, System.Int32 month, System.Int32 era)
  - [ConstField] const System.Int32 UmAlQuraEra

```

### `System.IO`（10 个类型）

```text
class System.IO.DirectoryNotFoundException  [mscorlib.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.IO.DriveNotFoundException  [mscorlib.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.IO.EndOfStreamException  [mscorlib.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.IO.FileNotFoundException  [mscorlib.dll | kept 9/11, stripped 2]
  - [Ctor] .ctor(System.String message, System.Exception innerException)
  - [Ctor] .ctor(System.String message, System.String fileName, System.Exception innerException)

class System.IO.FileStream  [mscorlib.dll | kept 33/42, stripped 9]
  - [Ctor] .ctor(Microsoft.Win32.SafeHandles.SafeFileHandle handle, System.IO.FileAccess access, System.Int32 bufferSize)
  - [Ctor] .ctor(System.IntPtr handle, System.IO.FileAccess access)
  - [Ctor] .ctor(System.IntPtr handle, System.IO.FileAccess access, System.Boolean ownsHandle)
  - [Ctor] .ctor(System.IntPtr handle, System.IO.FileAccess access, System.Boolean ownsHandle, System.Int32 bufferSize, System.Boolean isAsync)
  - [PropertyAccessor] System.IntPtr get_Handle()
  - [PropertyAccessor] System.Boolean get_IsAsync()
  - [Method] System.Void Flush(System.Boolean flushToDisk)
  - [Method] System.Void Lock(System.Int64 position, System.Int64 length)
  - [Method] System.Void Unlock(System.Int64 position, System.Int64 length)

class System.IO.PathTooLongException  [mscorlib.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.IO.StreamWriter  [mscorlib.dll | kept 22/28, stripped 6]
  - [Ctor] .ctor(System.IO.Stream stream, System.Text.Encoding encoding, System.Int32 bufferSize)
  - [PropertyAccessor] System.Boolean get_AutoFlush()
  - [Method] System.Threading.Tasks.Task WriteAsync(System.Char value)
  - [Method] System.Threading.Tasks.Task WriteAsync(System.String value)
  - [Method] System.Threading.Tasks.Task WriteLineAsync(System.Char value)
  - [Method] System.Threading.Tasks.Task WriteLineAsync(System.Char[] buffer, System.Int32 index, System.Int32 count)

class System.IO.StringWriter  [mscorlib.dll | kept 14/19, stripped 5]
  - [Method] System.Text.StringBuilder GetStringBuilder()
  - [Method] System.Threading.Tasks.Task WriteAsync(System.Char value)
  - [Method] System.Threading.Tasks.Task WriteAsync(System.String value)
  - [Method] System.Threading.Tasks.Task WriteLineAsync(System.Char value)
  - [Method] System.Threading.Tasks.Task WriteLineAsync(System.Char[] buffer, System.Int32 index, System.Int32 count)

class System.IO.TextWriter  [mscorlib.dll | kept 28/58, stripped 30]
  - [PropertyAccessor] System.Void set_NewLine(System.String value)
  - [Method] System.Void Write(System.Boolean value)
  - [Method] System.Void Write(System.Decimal value)
  - [Method] System.Void Write(System.Double value)
  - [Method] System.Void Write(System.Object value)
  - [Method] System.Void Write(System.Single value)
  - [Method] System.Void Write(System.String format, System.Object arg0)
  - [Method] System.Void Write(System.String format, System.Object arg0, System.Object arg1)
  - [Method] System.Void Write(System.String format, System.Object arg0, System.Object arg1, System.Object arg2)
  - [Method] System.Void Write(System.String format, System.Object[] arg)
  - [Method] System.Threading.Tasks.Task WriteAsync(System.Char value)
  - [Method] System.Threading.Tasks.Task WriteAsync(System.String value)
  - [Method] System.Void WriteLine(System.Boolean value)
  - [Method] System.Void WriteLine(System.Char value)
  - [Method] System.Void WriteLine(System.Char[] buffer)
  - [Method] System.Void WriteLine(System.Char[] buffer, System.Int32 index, System.Int32 count)
  - [Method] System.Void WriteLine(System.Decimal value)
  - [Method] System.Void WriteLine(System.Double value)
  - [Method] System.Void WriteLine(System.Int32 value)
  - [Method] System.Void WriteLine(System.Int64 value)
  - [Method] System.Void WriteLine(System.Object value)
  - [Method] System.Void WriteLine(System.Single value)
  - [Method] System.Void WriteLine(System.String format, System.Object arg0, System.Object arg1)
  - [Method] System.Void WriteLine(System.String format, System.Object arg0, System.Object arg1, System.Object arg2)
  - [Method] System.Void WriteLine(System.String format, System.Object[] arg)
  - [Method] System.Void WriteLine(System.UInt32 value)
  - [Method] System.Void WriteLine(System.UInt64 value)
  - [Method] System.Threading.Tasks.Task WriteLineAsync(System.Char value)
  - [Method] System.Threading.Tasks.Task WriteLineAsync(System.Char[] buffer)
  - [Method] System.Threading.Tasks.Task WriteLineAsync(System.Char[] buffer, System.Int32 index, System.Int32 count)

class System.IO.UnmanagedMemoryStream  [mscorlib.dll | kept 21/27, stripped 6]
  - [Ctor] .ctor(System.Byte* pointer, System.Int64 length)
  - [Ctor] .ctor(System.Runtime.InteropServices.SafeBuffer buffer, System.Int64 offset, System.Int64 length)
  - [Ctor] .ctor(System.Runtime.InteropServices.SafeBuffer buffer, System.Int64 offset, System.Int64 length, System.IO.FileAccess access)
  - [PropertyAccessor] System.Int64 get_Capacity()
  - [PropertyAccessor] System.Void set_PositionPointer(System.Byte* value)
  - [Method] System.Void Initialize(System.Runtime.InteropServices.SafeBuffer buffer, System.Int64 offset, System.Int64 length, System.IO.FileAccess access)

```

### `System.IO.Compression`（2 个类型）

```text
class System.IO.Compression.DeflateStream  [System.dll | kept 17/21, stripped 4]
  - [Ctor] .ctor(System.IO.Stream stream, System.IO.Compression.CompressionLevel compressionLevel)
  - [Ctor] .ctor(System.IO.Stream stream, System.IO.Compression.CompressionLevel compressionLevel, System.Boolean leaveOpen)
  - [Ctor] .ctor(System.IO.Stream stream, System.IO.Compression.CompressionMode mode, System.Boolean leaveOpen)
  - [PropertyAccessor] System.IO.Stream get_BaseStream()

class System.IO.Compression.GZipStream  [System.dll | kept 18/21, stripped 3]
  - [Ctor] .ctor(System.IO.Stream stream, System.IO.Compression.CompressionLevel compressionLevel)
  - [Ctor] .ctor(System.IO.Stream stream, System.IO.Compression.CompressionLevel compressionLevel, System.Boolean leaveOpen)
  - [PropertyAccessor] System.IO.Stream get_BaseStream()

```

### `System.Linq`（2 个类型）

```text
interface System.Linq.ILookup`2  [System.Core.dll | kept 0/3, stripped 3]
  - [PropertyAccessor] System.Int32 get_Count()
  - [PropertyAccessor] System.Collections.Generic.IEnumerable`1<!1> get_Item(!0 key)
  - [Method] System.Boolean Contains(!0 key)

class System.Linq.Lookup`2  [System.Core.dll | kept 3/5, stripped 2]
  - [PropertyAccessor] System.Int32 get_Count()
  - [Method] System.Boolean Contains(!0 key)

```

### `System.Linq.Expressions`（21 个类型）

```text
class System.Linq.Expressions.BlockExpression  [System.Core.dll | kept 5/7, stripped 2]
  - [PropertyAccessor] System.Linq.Expressions.Expression get_Result()
  - [Method] System.Linq.Expressions.BlockExpression Update(System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.ParameterExpression> variables, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.Expression> expressions)

class System.Linq.Expressions.DebugInfoExpression  [System.Core.dll | kept 7/9, stripped 2]
  - [PropertyAccessor] System.Int32 get_EndColumn()
  - [PropertyAccessor] System.Int32 get_StartColumn()

class System.Linq.Expressions.ElementInit  [System.Core.dll | kept 3/4, stripped 1]
  - [Method] System.Linq.Expressions.ElementInit Update(System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.Expression> arguments)

class System.Linq.Expressions.Expression  [System.Core.dll | kept 150/320, stripped 170]
  - [Ctor] .ctor(System.Linq.Expressions.ExpressionType nodeType, System.Type type)
  - [Method] static System.Linq.Expressions.BinaryExpression Add(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression AddAssign(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression AddAssign(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right, System.Reflection.MethodInfo method)
  - [Method] static System.Linq.Expressions.BinaryExpression AddAssignChecked(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression AddAssignChecked(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right, System.Reflection.MethodInfo method)
  - [Method] static System.Linq.Expressions.BinaryExpression AddChecked(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression And(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression AndAssign(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression AndAssign(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right, System.Reflection.MethodInfo method)
  - [Method] static System.Linq.Expressions.MethodCallExpression ArrayIndex(System.Linq.Expressions.Expression array, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.Expression> indexes)
  - [Method] static System.Linq.Expressions.MethodCallExpression ArrayIndex(System.Linq.Expressions.Expression array, System.Linq.Expressions.Expression[] indexes)
  - [Method] static System.Linq.Expressions.MemberAssignment Bind(System.Reflection.MemberInfo member, System.Linq.Expressions.Expression expression)
  - [Method] static System.Linq.Expressions.MemberAssignment Bind(System.Reflection.MethodInfo propertyAccessor, System.Linq.Expressions.Expression expression)
  - [Method] static System.Linq.Expressions.BlockExpression Block(System.Linq.Expressions.Expression[] expressions)
  - [Method] static System.Linq.Expressions.GotoExpression Break(System.Linq.Expressions.LabelTarget target, System.Linq.Expressions.Expression value)
  - [Method] static System.Linq.Expressions.GotoExpression Break(System.Linq.Expressions.LabelTarget target, System.Linq.Expressions.Expression value, System.Type type)
  - [Method] static System.Linq.Expressions.GotoExpression Break(System.Linq.Expressions.LabelTarget target, System.Type type)
  - [Method] static System.Linq.Expressions.MethodCallExpression Call(System.Type type, System.String methodName, System.Type[] typeArguments, System.Linq.Expressions.Expression[] arguments)
  - [Method] static System.Linq.Expressions.CatchBlock Catch(System.Linq.Expressions.ParameterExpression variable, System.Linq.Expressions.Expression body)
  - [Method] static System.Linq.Expressions.CatchBlock Catch(System.Linq.Expressions.ParameterExpression variable, System.Linq.Expressions.Expression body, System.Linq.Expressions.Expression filter)
  - [Method] static System.Linq.Expressions.CatchBlock Catch(System.Type type, System.Linq.Expressions.Expression body)
  - [Method] static System.Linq.Expressions.CatchBlock Catch(System.Type type, System.Linq.Expressions.Expression body, System.Linq.Expressions.Expression filter)
  - [Method] static System.Linq.Expressions.DebugInfoExpression ClearDebugInfo(System.Linq.Expressions.SymbolDocumentInfo document)
  - [Method] static System.Linq.Expressions.BinaryExpression Coalesce(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.GotoExpression Continue(System.Linq.Expressions.LabelTarget target)
  - [Method] static System.Linq.Expressions.GotoExpression Continue(System.Linq.Expressions.LabelTarget target, System.Type type)
  - [Method] static System.Linq.Expressions.UnaryExpression ConvertChecked(System.Linq.Expressions.Expression expression, System.Type type)
  - [Method] static System.Linq.Expressions.DebugInfoExpression DebugInfo(System.Linq.Expressions.SymbolDocumentInfo document, System.Int32 startLine, System.Int32 startColumn, System.Int32 endLine, System.Int32 endColumn)
  - [Method] static System.Linq.Expressions.UnaryExpression Decrement(System.Linq.Expressions.Expression expression)
  - [Method] static System.Linq.Expressions.BinaryExpression Divide(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression DivideAssign(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression DivideAssign(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right, System.Reflection.MethodInfo method)
  - [Method] static System.Linq.Expressions.DynamicExpression Dynamic(System.Runtime.CompilerServices.CallSiteBinder binder, System.Type returnType, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.Expression> arguments)
  - [Method] static System.Linq.Expressions.DynamicExpression Dynamic(System.Runtime.CompilerServices.CallSiteBinder binder, System.Type returnType, System.Linq.Expressions.Expression arg0)
  - [Method] static System.Linq.Expressions.DynamicExpression Dynamic(System.Runtime.CompilerServices.CallSiteBinder binder, System.Type returnType, System.Linq.Expressions.Expression arg0, System.Linq.Expressions.Expression arg1)
  - [Method] static System.Linq.Expressions.DynamicExpression Dynamic(System.Runtime.CompilerServices.CallSiteBinder binder, System.Type returnType, System.Linq.Expressions.Expression arg0, System.Linq.Expressions.Expression arg1, System.Linq.Expressions.Expression arg2)
  - [Method] static System.Linq.Expressions.DynamicExpression Dynamic(System.Runtime.CompilerServices.CallSiteBinder binder, System.Type returnType, System.Linq.Expressions.Expression arg0, System.Linq.Expressions.Expression arg1, System.Linq.Expressions.Expression arg2, System.Linq.Expressions.Expression arg3)
  - [Method] static System.Linq.Expressions.DynamicExpression Dynamic(System.Runtime.CompilerServices.CallSiteBinder binder, System.Type returnType, System.Linq.Expressions.Expression[] arguments)
  - [Method] static System.Linq.Expressions.ElementInit ElementInit(System.Reflection.MethodInfo addMethod, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.Expression> arguments)
  - [Method] static System.Linq.Expressions.ElementInit ElementInit(System.Reflection.MethodInfo addMethod, System.Linq.Expressions.Expression[] arguments)
  - [Method] static System.Linq.Expressions.BinaryExpression ExclusiveOr(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression ExclusiveOrAssign(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression ExclusiveOrAssign(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right, System.Reflection.MethodInfo method)
  - [Method] static System.Linq.Expressions.MemberExpression Field(System.Linq.Expressions.Expression expression, System.Type type, System.String fieldName)
  - [Method] static System.Type GetActionType(System.Type[] typeArgs)
  - [Method] static System.Type GetDelegateType(System.Type[] typeArgs)
  - [Method] static System.Type GetFuncType(System.Type[] typeArgs)
  - [Method] static System.Linq.Expressions.GotoExpression Goto(System.Linq.Expressions.LabelTarget target)
  - [Method] static System.Linq.Expressions.GotoExpression Goto(System.Linq.Expressions.LabelTarget target, System.Linq.Expressions.Expression value, System.Type type)
  - [Method] static System.Linq.Expressions.BinaryExpression GreaterThan(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression GreaterThanOrEqual(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.ConditionalExpression IfThenElse(System.Linq.Expressions.Expression test, System.Linq.Expressions.Expression ifTrue, System.Linq.Expressions.Expression ifFalse)
  - [Method] static System.Linq.Expressions.UnaryExpression Increment(System.Linq.Expressions.Expression expression)
  - [Method] static System.Linq.Expressions.InvocationExpression Invoke(System.Linq.Expressions.Expression expression, System.Linq.Expressions.Expression[] arguments)
  - [Method] static System.Linq.Expressions.UnaryExpression IsFalse(System.Linq.Expressions.Expression expression)
  - [Method] static System.Linq.Expressions.UnaryExpression IsTrue(System.Linq.Expressions.Expression expression)
  - [Method] static System.Linq.Expressions.LambdaExpression Lambda(System.Linq.Expressions.Expression body, System.Boolean tailCall, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.ParameterExpression> parameters)
  - [Method] static System.Linq.Expressions.LambdaExpression Lambda(System.Linq.Expressions.Expression body, System.Boolean tailCall, System.Linq.Expressions.ParameterExpression[] parameters)
  - [Method] static System.Linq.Expressions.LambdaExpression Lambda(System.Linq.Expressions.Expression body, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.ParameterExpression> parameters)
  - [Method] static System.Linq.Expressions.LambdaExpression Lambda(System.Linq.Expressions.Expression body, System.Linq.Expressions.ParameterExpression[] parameters)
  - [Method] static System.Linq.Expressions.LambdaExpression Lambda(System.Linq.Expressions.Expression body, System.String name, System.Boolean tailCall, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.ParameterExpression> parameters)
  - [Method] static System.Linq.Expressions.LambdaExpression Lambda(System.Linq.Expressions.Expression body, System.String name, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.ParameterExpression> parameters)
  - [Method] static System.Linq.Expressions.LambdaExpression Lambda(System.Type delegateType, System.Linq.Expressions.Expression body, System.Boolean tailCall, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.ParameterExpression> parameters)
  - [Method] static System.Linq.Expressions.LambdaExpression Lambda(System.Type delegateType, System.Linq.Expressions.Expression body, System.Boolean tailCall, System.Linq.Expressions.ParameterExpression[] parameters)
  - [Method] static System.Linq.Expressions.LambdaExpression Lambda(System.Type delegateType, System.Linq.Expressions.Expression body, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.ParameterExpression> parameters)
  - [Method] static System.Linq.Expressions.LambdaExpression Lambda(System.Type delegateType, System.Linq.Expressions.Expression body, System.String name, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.ParameterExpression> parameters)
  - [Method] static System.Linq.Expressions.Expression`1<!!0> Lambda<TDelegate>(System.Linq.Expressions.Expression body, System.Boolean tailCall, System.Linq.Expressions.ParameterExpression[] parameters)
  - [Method] static System.Linq.Expressions.Expression`1<!!0> Lambda<TDelegate>(System.Linq.Expressions.Expression body, System.String name, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.ParameterExpression> parameters)
  - [Method] static System.Linq.Expressions.BinaryExpression LeftShift(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression LeftShiftAssign(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression LeftShiftAssign(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right, System.Reflection.MethodInfo method)
  - [Method] static System.Linq.Expressions.BinaryExpression LessThan(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression LessThanOrEqual(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.MemberListBinding ListBind(System.Reflection.MemberInfo member, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.ElementInit> initializers)
  - [Method] static System.Linq.Expressions.MemberListBinding ListBind(System.Reflection.MemberInfo member, System.Linq.Expressions.ElementInit[] initializers)
  - [Method] static System.Linq.Expressions.MemberListBinding ListBind(System.Reflection.MethodInfo propertyAccessor, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.ElementInit> initializers)
  - [Method] static System.Linq.Expressions.MemberListBinding ListBind(System.Reflection.MethodInfo propertyAccessor, System.Linq.Expressions.ElementInit[] initializers)
  - [Method] static System.Linq.Expressions.ListInitExpression ListInit(System.Linq.Expressions.NewExpression newExpression, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.ElementInit> initializers)
  - [Method] static System.Linq.Expressions.ListInitExpression ListInit(System.Linq.Expressions.NewExpression newExpression, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.Expression> initializers)
  - [Method] static System.Linq.Expressions.ListInitExpression ListInit(System.Linq.Expressions.NewExpression newExpression, System.Linq.Expressions.ElementInit[] initializers)
  - [Method] static System.Linq.Expressions.ListInitExpression ListInit(System.Linq.Expressions.NewExpression newExpression, System.Linq.Expressions.Expression[] initializers)
  - [Method] static System.Linq.Expressions.ListInitExpression ListInit(System.Linq.Expressions.NewExpression newExpression, System.Reflection.MethodInfo addMethod, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.Expression> initializers)
  - [Method] static System.Linq.Expressions.ListInitExpression ListInit(System.Linq.Expressions.NewExpression newExpression, System.Reflection.MethodInfo addMethod, System.Linq.Expressions.Expression[] initializers)
  - [Method] static System.Linq.Expressions.LoopExpression Loop(System.Linq.Expressions.Expression body)
  - [Method] static System.Linq.Expressions.LoopExpression Loop(System.Linq.Expressions.Expression body, System.Linq.Expressions.LabelTarget break)
  - [Method] static System.Linq.Expressions.BinaryExpression MakeBinary(System.Linq.Expressions.ExpressionType binaryType, System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.DynamicExpression MakeDynamic(System.Type delegateType, System.Runtime.CompilerServices.CallSiteBinder binder, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.Expression> arguments)
  - [Method] static System.Linq.Expressions.DynamicExpression MakeDynamic(System.Type delegateType, System.Runtime.CompilerServices.CallSiteBinder binder, System.Linq.Expressions.Expression arg0)
  - [Method] static System.Linq.Expressions.DynamicExpression MakeDynamic(System.Type delegateType, System.Runtime.CompilerServices.CallSiteBinder binder, System.Linq.Expressions.Expression arg0, System.Linq.Expressions.Expression arg1)
  - [Method] static System.Linq.Expressions.DynamicExpression MakeDynamic(System.Type delegateType, System.Runtime.CompilerServices.CallSiteBinder binder, System.Linq.Expressions.Expression arg0, System.Linq.Expressions.Expression arg1, System.Linq.Expressions.Expression arg2)
  - [Method] static System.Linq.Expressions.DynamicExpression MakeDynamic(System.Type delegateType, System.Runtime.CompilerServices.CallSiteBinder binder, System.Linq.Expressions.Expression arg0, System.Linq.Expressions.Expression arg1, System.Linq.Expressions.Expression arg2, System.Linq.Expressions.Expression arg3)
  - [Method] static System.Linq.Expressions.DynamicExpression MakeDynamic(System.Type delegateType, System.Runtime.CompilerServices.CallSiteBinder binder, System.Linq.Expressions.Expression[] arguments)
  - [Method] static System.Linq.Expressions.UnaryExpression MakeUnary(System.Linq.Expressions.ExpressionType unaryType, System.Linq.Expressions.Expression operand, System.Type type)
  - [Method] static System.Linq.Expressions.MemberMemberBinding MemberBind(System.Reflection.MemberInfo member, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.MemberBinding> bindings)
  - [Method] static System.Linq.Expressions.MemberMemberBinding MemberBind(System.Reflection.MemberInfo member, System.Linq.Expressions.MemberBinding[] bindings)
  - [Method] static System.Linq.Expressions.MemberMemberBinding MemberBind(System.Reflection.MethodInfo propertyAccessor, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.MemberBinding> bindings)
  - [Method] static System.Linq.Expressions.MemberMemberBinding MemberBind(System.Reflection.MethodInfo propertyAccessor, System.Linq.Expressions.MemberBinding[] bindings)
  - [Method] static System.Linq.Expressions.MemberInitExpression MemberInit(System.Linq.Expressions.NewExpression newExpression, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.MemberBinding> bindings)
  - [Method] static System.Linq.Expressions.MemberInitExpression MemberInit(System.Linq.Expressions.NewExpression newExpression, System.Linq.Expressions.MemberBinding[] bindings)
  - [Method] static System.Linq.Expressions.BinaryExpression Modulo(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression ModuloAssign(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression ModuloAssign(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right, System.Reflection.MethodInfo method)
  - [Method] static System.Linq.Expressions.BinaryExpression Multiply(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression MultiplyAssign(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression MultiplyAssign(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right, System.Reflection.MethodInfo method)
  - [Method] static System.Linq.Expressions.BinaryExpression MultiplyAssignChecked(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression MultiplyAssignChecked(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right, System.Reflection.MethodInfo method)
  - [Method] static System.Linq.Expressions.BinaryExpression MultiplyChecked(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.UnaryExpression Negate(System.Linq.Expressions.Expression expression)
  - [Method] static System.Linq.Expressions.UnaryExpression NegateChecked(System.Linq.Expressions.Expression expression)
  - [Method] static System.Linq.Expressions.NewExpression New(System.Reflection.ConstructorInfo constructor)
  - [Method] static System.Linq.Expressions.NewExpression New(System.Reflection.ConstructorInfo constructor, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.Expression> arguments)
  - [Method] static System.Linq.Expressions.NewExpression New(System.Reflection.ConstructorInfo constructor, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.Expression> arguments, System.Collections.Generic.IEnumerable`1<System.Reflection.MemberInfo> members)
  - [Method] static System.Linq.Expressions.NewExpression New(System.Reflection.ConstructorInfo constructor, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.Expression> arguments, System.Reflection.MemberInfo[] members)
  - [Method] static System.Linq.Expressions.NewExpression New(System.Reflection.ConstructorInfo constructor, System.Linq.Expressions.Expression[] arguments)
  - [Method] static System.Linq.Expressions.NewExpression New(System.Type type)
  - [Method] static System.Linq.Expressions.NewArrayExpression NewArrayBounds(System.Type type, System.Linq.Expressions.Expression[] bounds)
  - [Method] static System.Linq.Expressions.UnaryExpression OnesComplement(System.Linq.Expressions.Expression expression)
  - [Method] static System.Linq.Expressions.BinaryExpression Or(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression OrAssign(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression OrAssign(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right, System.Reflection.MethodInfo method)
  - [Method] static System.Linq.Expressions.BinaryExpression OrElse(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.UnaryExpression PostDecrementAssign(System.Linq.Expressions.Expression expression)
  - [Method] static System.Linq.Expressions.UnaryExpression PostIncrementAssign(System.Linq.Expressions.Expression expression)
  - [Method] static System.Linq.Expressions.BinaryExpression Power(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression PowerAssign(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression PowerAssign(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right, System.Reflection.MethodInfo method)
  - [Method] static System.Linq.Expressions.UnaryExpression PreDecrementAssign(System.Linq.Expressions.Expression expression)
  - [Method] static System.Linq.Expressions.MemberExpression Property(System.Linq.Expressions.Expression expression, System.Reflection.MethodInfo propertyAccessor)
  - [Method] static System.Linq.Expressions.IndexExpression Property(System.Linq.Expressions.Expression instance, System.Reflection.PropertyInfo indexer, System.Linq.Expressions.Expression[] arguments)
  - [Method] static System.Linq.Expressions.IndexExpression Property(System.Linq.Expressions.Expression instance, System.String propertyName, System.Linq.Expressions.Expression[] arguments)
  - [Method] static System.Linq.Expressions.MemberExpression Property(System.Linq.Expressions.Expression expression, System.Type type, System.String propertyName)
  - [Method] static System.Linq.Expressions.MemberExpression PropertyOrField(System.Linq.Expressions.Expression expression, System.String propertyOrFieldName)
  - [Method] System.Linq.Expressions.Expression ReduceExtensions()
  - [Method] static System.Linq.Expressions.UnaryExpression Rethrow()
  - [Method] static System.Linq.Expressions.UnaryExpression Rethrow(System.Type type)
  - [Method] static System.Linq.Expressions.GotoExpression Return(System.Linq.Expressions.LabelTarget target, System.Linq.Expressions.Expression value, System.Type type)
  - [Method] static System.Linq.Expressions.GotoExpression Return(System.Linq.Expressions.LabelTarget target, System.Type type)
  - [Method] static System.Linq.Expressions.BinaryExpression RightShift(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression RightShiftAssign(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression RightShiftAssign(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right, System.Reflection.MethodInfo method)
  - [Method] static System.Linq.Expressions.RuntimeVariablesExpression RuntimeVariables(System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.ParameterExpression> variables)
  - [Method] static System.Linq.Expressions.RuntimeVariablesExpression RuntimeVariables(System.Linq.Expressions.ParameterExpression[] variables)
  - [Method] static System.Linq.Expressions.BinaryExpression Subtract(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression SubtractAssign(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression SubtractAssign(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right, System.Reflection.MethodInfo method)
  - [Method] static System.Linq.Expressions.BinaryExpression SubtractAssignChecked(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.BinaryExpression SubtractAssignChecked(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right, System.Reflection.MethodInfo method)
  - [Method] static System.Linq.Expressions.BinaryExpression SubtractChecked(System.Linq.Expressions.Expression left, System.Linq.Expressions.Expression right)
  - [Method] static System.Linq.Expressions.SwitchExpression Switch(System.Linq.Expressions.Expression switchValue, System.Linq.Expressions.Expression defaultBody, System.Linq.Expressions.SwitchCase[] cases)
  - [Method] static System.Linq.Expressions.SwitchExpression Switch(System.Linq.Expressions.Expression switchValue, System.Linq.Expressions.Expression defaultBody, System.Reflection.MethodInfo comparison, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.SwitchCase> cases)
  - [Method] static System.Linq.Expressions.SwitchExpression Switch(System.Linq.Expressions.Expression switchValue, System.Linq.Expressions.Expression defaultBody, System.Reflection.MethodInfo comparison, System.Linq.Expressions.SwitchCase[] cases)
  - [Method] static System.Linq.Expressions.SwitchExpression Switch(System.Linq.Expressions.Expression switchValue, System.Linq.Expressions.SwitchCase[] cases)
  - [Method] static System.Linq.Expressions.SwitchExpression Switch(System.Type type, System.Linq.Expressions.Expression switchValue, System.Linq.Expressions.Expression defaultBody, System.Reflection.MethodInfo comparison, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.SwitchCase> cases)
  - [Method] static System.Linq.Expressions.SwitchExpression Switch(System.Type type, System.Linq.Expressions.Expression switchValue, System.Linq.Expressions.Expression defaultBody, System.Reflection.MethodInfo comparison, System.Linq.Expressions.SwitchCase[] cases)
  - [Method] static System.Linq.Expressions.SwitchCase SwitchCase(System.Linq.Expressions.Expression body, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.Expression> testValues)
  - [Method] static System.Linq.Expressions.SwitchCase SwitchCase(System.Linq.Expressions.Expression body, System.Linq.Expressions.Expression[] testValues)
  - [Method] static System.Linq.Expressions.SymbolDocumentInfo SymbolDocument(System.String fileName)
  - [Method] static System.Linq.Expressions.SymbolDocumentInfo SymbolDocument(System.String fileName, System.Guid language)
  - [Method] static System.Linq.Expressions.SymbolDocumentInfo SymbolDocument(System.String fileName, System.Guid language, System.Guid languageVendor)
  - [Method] static System.Linq.Expressions.SymbolDocumentInfo SymbolDocument(System.String fileName, System.Guid language, System.Guid languageVendor, System.Guid documentType)
  - [Method] static System.Linq.Expressions.UnaryExpression Throw(System.Linq.Expressions.Expression value)
  - [Method] static System.Linq.Expressions.TryExpression TryCatch(System.Linq.Expressions.Expression body, System.Linq.Expressions.CatchBlock[] handlers)
  - [Method] static System.Linq.Expressions.TryExpression TryCatchFinally(System.Linq.Expressions.Expression body, System.Linq.Expressions.Expression finally, System.Linq.Expressions.CatchBlock[] handlers)
  - [Method] static System.Linq.Expressions.TryExpression TryFault(System.Linq.Expressions.Expression body, System.Linq.Expressions.Expression fault)
  - [Method] static System.Boolean TryGetActionType(System.Type[] typeArgs, System.Type& actionType)
  - [Method] static System.Boolean TryGetFuncType(System.Type[] typeArgs, System.Type& funcType)
  - [Method] static System.Linq.Expressions.UnaryExpression UnaryPlus(System.Linq.Expressions.Expression expression)
  - [Method] static System.Linq.Expressions.ParameterExpression Variable(System.Type type)

class System.Linq.Expressions.ExpressionVisitor  [System.Core.dll | kept 27/40, stripped 13]
  - [Method] System.Linq.Expressions.Expression VisitDebugInfo(System.Linq.Expressions.DebugInfoExpression node)
  - [Method] System.Linq.Expressions.Expression VisitDynamic(System.Linq.Expressions.DynamicExpression node)
  - [Method] System.Linq.Expressions.ElementInit VisitElementInit(System.Linq.Expressions.ElementInit node)
  - [Method] System.Linq.Expressions.Expression VisitListInit(System.Linq.Expressions.ListInitExpression node)
  - [Method] System.Linq.Expressions.MemberAssignment VisitMemberAssignment(System.Linq.Expressions.MemberAssignment node)
  - [Method] System.Linq.Expressions.MemberBinding VisitMemberBinding(System.Linq.Expressions.MemberBinding node)
  - [Method] System.Linq.Expressions.Expression VisitMemberInit(System.Linq.Expressions.MemberInitExpression node)
  - [Method] System.Linq.Expressions.MemberListBinding VisitMemberListBinding(System.Linq.Expressions.MemberListBinding node)
  - [Method] System.Linq.Expressions.MemberMemberBinding VisitMemberMemberBinding(System.Linq.Expressions.MemberMemberBinding node)
  - [Method] System.Linq.Expressions.Expression VisitNew(System.Linq.Expressions.NewExpression node)
  - [Method] System.Linq.Expressions.Expression VisitRuntimeVariables(System.Linq.Expressions.RuntimeVariablesExpression node)
  - [Method] System.Linq.Expressions.Expression VisitSwitch(System.Linq.Expressions.SwitchExpression node)
  - [Method] System.Linq.Expressions.SwitchCase VisitSwitchCase(System.Linq.Expressions.SwitchCase node)

class System.Linq.Expressions.Expression`1  [System.Core.dll | kept 3/5, stripped 2]
  - [Method] !0 Compile(System.Runtime.CompilerServices.DebugInfoGenerator debugInfoGenerator)
  - [Method] System.Linq.Expressions.Expression`1<!0> Update(System.Linq.Expressions.Expression body, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.ParameterExpression> parameters)

class System.Linq.Expressions.IndexExpression  [System.Core.dll | kept 5/7, stripped 2]
  - [PropertyAccessor] System.Collections.ObjectModel.ReadOnlyCollection`1<System.Linq.Expressions.Expression> get_Arguments()
  - [Method] System.Linq.Expressions.IndexExpression Update(System.Linq.Expressions.Expression object, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.Expression> arguments)

class System.Linq.Expressions.InvocationExpression  [System.Core.dll | kept 4/6, stripped 2]
  - [PropertyAccessor] System.Collections.ObjectModel.ReadOnlyCollection`1<System.Linq.Expressions.Expression> get_Arguments()
  - [Method] System.Linq.Expressions.InvocationExpression Update(System.Linq.Expressions.Expression expression, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.Expression> arguments)

class System.Linq.Expressions.LambdaExpression  [System.Core.dll | kept 6/10, stripped 4]
  - [PropertyAccessor] System.Collections.ObjectModel.ReadOnlyCollection`1<System.Linq.Expressions.ParameterExpression> get_Parameters()
  - [Method] System.Delegate Compile()
  - [Method] System.Delegate Compile(System.Boolean preferInterpretation)
  - [Method] System.Delegate Compile(System.Runtime.CompilerServices.DebugInfoGenerator debugInfoGenerator)

class System.Linq.Expressions.ListInitExpression  [System.Core.dll | kept 7/8, stripped 1]
  - [Method] System.Linq.Expressions.ListInitExpression Update(System.Linq.Expressions.NewExpression newExpression, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.ElementInit> initializers)

class System.Linq.Expressions.MemberAssignment  [System.Core.dll | kept 1/2, stripped 1]
  - [Method] System.Linq.Expressions.MemberAssignment Update(System.Linq.Expressions.Expression expression)

class System.Linq.Expressions.MemberBinding  [System.Core.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.Linq.Expressions.MemberBindingType type, System.Reflection.MemberInfo member)

class System.Linq.Expressions.MemberInitExpression  [System.Core.dll | kept 7/8, stripped 1]
  - [Method] System.Linq.Expressions.MemberInitExpression Update(System.Linq.Expressions.NewExpression newExpression, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.MemberBinding> bindings)

class System.Linq.Expressions.MemberListBinding  [System.Core.dll | kept 1/2, stripped 1]
  - [Method] System.Linq.Expressions.MemberListBinding Update(System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.ElementInit> initializers)

class System.Linq.Expressions.MemberMemberBinding  [System.Core.dll | kept 1/2, stripped 1]
  - [Method] System.Linq.Expressions.MemberMemberBinding Update(System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.MemberBinding> bindings)

class System.Linq.Expressions.MethodCallExpression  [System.Core.dll | kept 5/7, stripped 2]
  - [PropertyAccessor] System.Collections.ObjectModel.ReadOnlyCollection`1<System.Linq.Expressions.Expression> get_Arguments()
  - [Method] System.Linq.Expressions.MethodCallExpression Update(System.Linq.Expressions.Expression object, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.Expression> arguments)

class System.Linq.Expressions.NewExpression  [System.Core.dll | kept 4/7, stripped 3]
  - [PropertyAccessor] System.Collections.ObjectModel.ReadOnlyCollection`1<System.Linq.Expressions.Expression> get_Arguments()
  - [PropertyAccessor] System.Collections.ObjectModel.ReadOnlyCollection`1<System.Reflection.MemberInfo> get_Members()
  - [Method] System.Linq.Expressions.NewExpression Update(System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.Expression> arguments)

class System.Linq.Expressions.RuntimeVariablesExpression  [System.Core.dll | kept 4/5, stripped 1]
  - [Method] System.Linq.Expressions.RuntimeVariablesExpression Update(System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.ParameterExpression> variables)

class System.Linq.Expressions.SwitchCase  [System.Core.dll | kept 3/4, stripped 1]
  - [Method] System.Linq.Expressions.SwitchCase Update(System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.Expression> testValues, System.Linq.Expressions.Expression body)

class System.Linq.Expressions.SwitchExpression  [System.Core.dll | kept 7/8, stripped 1]
  - [Method] System.Linq.Expressions.SwitchExpression Update(System.Linq.Expressions.Expression switchValue, System.Collections.Generic.IEnumerable`1<System.Linq.Expressions.SwitchCase> cases, System.Linq.Expressions.Expression defaultBody)

class System.Linq.Expressions.SymbolDocumentInfo  [System.Core.dll | kept 1/4, stripped 3]
  - [PropertyAccessor] System.Guid get_DocumentType()
  - [PropertyAccessor] System.Guid get_Language()
  - [PropertyAccessor] System.Guid get_LanguageVendor()

```

### `System.Net`（22 个类型）

```text
class System.Net.AuthenticationManager  [System.dll | kept 2/9, stripped 7]
  - [PropertyAccessor] static System.Net.ICredentialPolicy get_CredentialPolicy()
  - [PropertyAccessor] static System.Void set_CredentialPolicy(System.Net.ICredentialPolicy value)
  - [PropertyAccessor] static System.Collections.Specialized.StringDictionary get_CustomTargetNameDictionary()
  - [PropertyAccessor] static System.Collections.IEnumerator get_RegisteredModules()
  - [Method] static System.Void Register(System.Net.IAuthenticationModule authenticationModule)
  - [Method] static System.Void Unregister(System.Net.IAuthenticationModule authenticationModule)
  - [Method] static System.Void Unregister(System.String authenticationScheme)

class System.Net.Authorization  [System.dll | kept 4/10, stripped 6]
  - [Ctor] .ctor(System.String token, System.Boolean finished, System.String connectionGroupId)
  - [PropertyAccessor] System.String get_ConnectionGroupId()
  - [PropertyAccessor] System.Boolean get_MutuallyAuthenticated()
  - [PropertyAccessor] System.Void set_MutuallyAuthenticated(System.Boolean value)
  - [PropertyAccessor] System.String[] get_ProtectionRealm()
  - [PropertyAccessor] System.Void set_ProtectionRealm(System.String[] value)

delegate System.Net.BindIPEndPoint  [System.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Net.ServicePoint servicePoint, System.Net.IPEndPoint remoteEndPoint, System.Int32 retryCount, System.AsyncCallback callback, System.Object object)
  - [Method] System.Net.IPEndPoint EndInvoke(System.IAsyncResult result)

class System.Net.Cookie  [System.dll | kept 23/34, stripped 11]
  - [Ctor] .ctor(System.String name, System.String value)
  - [Ctor] .ctor(System.String name, System.String value, System.String path)
  - [Ctor] .ctor(System.String name, System.String value, System.String path, System.String domain)
  - [PropertyAccessor] System.Uri get_CommentUri()
  - [PropertyAccessor] System.Boolean get_Discard()
  - [PropertyAccessor] System.Void set_Expired(System.Boolean value)
  - [PropertyAccessor] System.DateTime get_Expires()
  - [PropertyAccessor] System.Boolean get_HttpOnly()
  - [PropertyAccessor] System.Void set_Name(System.String value)
  - [PropertyAccessor] System.String get_Port()
  - [PropertyAccessor] System.DateTime get_TimeStamp()

class System.Net.CookieCollection  [System.dll | kept 9/12, stripped 3]
  - [PropertyAccessor] System.Boolean get_IsReadOnly()
  - [PropertyAccessor] System.Net.Cookie get_Item(System.String name)
  - [Method] System.Void CopyTo(System.Net.Cookie[] array, System.Int32 index)

class System.Net.CookieContainer  [System.dll | kept 2/20, stripped 18]
  - [Ctor] .ctor(System.Int32 capacity)
  - [Ctor] .ctor(System.Int32 capacity, System.Int32 perDomainCapacity, System.Int32 maxCookieSize)
  - [PropertyAccessor] System.Int32 get_Capacity()
  - [PropertyAccessor] System.Void set_Capacity(System.Int32 value)
  - [PropertyAccessor] System.Int32 get_Count()
  - [PropertyAccessor] System.Int32 get_MaxCookieSize()
  - [PropertyAccessor] System.Void set_MaxCookieSize(System.Int32 value)
  - [PropertyAccessor] System.Int32 get_PerDomainCapacity()
  - [PropertyAccessor] System.Void set_PerDomainCapacity(System.Int32 value)
  - [Method] System.Void Add(System.Net.Cookie cookie)
  - [Method] System.Void Add(System.Net.CookieCollection cookies)
  - [Method] System.Void Add(System.Uri uri, System.Net.Cookie cookie)
  - [Method] System.Void Add(System.Uri uri, System.Net.CookieCollection cookies)
  - [Method] System.Net.CookieCollection GetCookies(System.Uri uri)
  - [Method] System.Void SetCookies(System.Uri uri, System.String cookieHeader)
  - [ConstField] const System.Int32 DefaultCookieLengthLimit
  - [ConstField] const System.Int32 DefaultCookieLimit
  - [ConstField] const System.Int32 DefaultPerDomainCookieLimit

class System.Net.CredentialCache  [System.dll | kept 2/10, stripped 8]
  - [Ctor] .ctor()
  - [Method] System.Void Add(System.String host, System.Int32 port, System.String authenticationType, System.Net.NetworkCredential credential)
  - [Method] System.Void Add(System.Uri uriPrefix, System.String authType, System.Net.NetworkCredential cred)
  - [Method] System.Net.NetworkCredential GetCredential(System.String host, System.Int32 port, System.String authenticationType)
  - [Method] System.Net.NetworkCredential GetCredential(System.Uri uriPrefix, System.String authType)
  - [Method] System.Collections.IEnumerator GetEnumerator()
  - [Method] System.Void Remove(System.String host, System.Int32 port, System.String authenticationType)
  - [Method] System.Void Remove(System.Uri uriPrefix, System.String authType)

class System.Net.DnsEndPoint  [System.dll | kept 6/8, stripped 2]
  - [Ctor] .ctor(System.String host, System.Int32 port)
  - [Ctor] .ctor(System.String host, System.Int32 port, System.Net.Sockets.AddressFamily addressFamily)

class System.Net.FtpWebRequest  [System.dll | kept 36/47, stripped 11]
  - [PropertyAccessor] System.Void set_ClientCertificates(System.Security.Cryptography.X509Certificates.X509CertificateCollection value)
  - [PropertyAccessor] System.Void set_ContentOffset(System.Int64 value)
  - [PropertyAccessor] static System.Void set_DefaultCachePolicy(System.Net.Cache.RequestCachePolicy value)
  - [PropertyAccessor] System.Void set_EnableSsl(System.Boolean value)
  - [PropertyAccessor] System.Boolean get_KeepAlive()
  - [PropertyAccessor] System.Void set_KeepAlive(System.Boolean value)
  - [PropertyAccessor] System.Void set_ReadWriteTimeout(System.Int32 value)
  - [PropertyAccessor] System.Void set_RenameTo(System.String value)
  - [PropertyAccessor] System.Net.ServicePoint get_ServicePoint()
  - [PropertyAccessor] System.Void set_UseBinary(System.Boolean value)
  - [PropertyAccessor] System.Void set_UsePassive(System.Boolean value)

class System.Net.FtpWebResponse  [System.dll | kept 7/12, stripped 5]
  - [PropertyAccessor] System.String get_BannerMessage()
  - [PropertyAccessor] System.String get_ExitMessage()
  - [PropertyAccessor] System.DateTime get_LastModified()
  - [PropertyAccessor] System.String get_StatusDescription()
  - [PropertyAccessor] System.String get_WelcomeMessage()

delegate System.Net.HttpContinueDelegate  [System.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Int32 StatusCode, System.Net.WebHeaderCollection httpHeaders, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.Net.HttpWebRequest  [System.dll | kept 102/104, stripped 2]
  - [PropertyAccessor] static System.Net.Cache.RequestCachePolicy get_DefaultCachePolicy()
  - [PropertyAccessor] static System.Void set_DefaultCachePolicy(System.Net.Cache.RequestCachePolicy value)

interface System.Net.IAuthenticationModule  [System.dll | kept 3/4, stripped 1]
  - [PropertyAccessor] System.Boolean get_CanPreAuthenticate()

interface System.Net.ICredentialPolicy  [System.dll | kept 0/1, stripped 1]
  - [Method] System.Boolean ShouldSendCredential(System.Uri challengeUri, System.Net.WebRequest request, System.Net.NetworkCredential credential, System.Net.IAuthenticationModule authenticationModule)

class System.Net.IPHostEntry  [System.dll | kept 6/7, stripped 1]
  - [PropertyAccessor] System.String[] get_Aliases()

class System.Net.NetworkCredential  [System.dll | kept 9/15, stripped 6]
  - [Ctor] .ctor()
  - [Ctor] .ctor(System.String userName, System.Security.SecureString password)
  - [Ctor] .ctor(System.String userName, System.Security.SecureString password, System.String domain)
  - [PropertyAccessor] System.Security.SecureString get_SecurePassword()
  - [PropertyAccessor] System.Void set_SecurePassword(System.Security.SecureString value)
  - [Method] System.Net.NetworkCredential GetCredential(System.String host, System.Int32 port, System.String authenticationType)

class System.Net.ServicePoint  [System.dll | kept 7/24, stripped 17]
  - [PropertyAccessor] System.Net.BindIPEndPoint get_BindIPEndPointDelegate()
  - [PropertyAccessor] System.Void set_BindIPEndPointDelegate(System.Net.BindIPEndPoint value)
  - [PropertyAccessor] System.Security.Cryptography.X509Certificates.X509Certificate get_Certificate()
  - [PropertyAccessor] System.Security.Cryptography.X509Certificates.X509Certificate get_ClientCertificate()
  - [PropertyAccessor] System.Int32 get_ConnectionLeaseTimeout()
  - [PropertyAccessor] System.Void set_ConnectionLeaseTimeout(System.Int32 value)
  - [PropertyAccessor] System.Void set_ConnectionLimit(System.Int32 value)
  - [PropertyAccessor] System.String get_ConnectionName()
  - [PropertyAccessor] System.Int32 get_CurrentConnections()
  - [PropertyAccessor] System.Boolean get_Expect100Continue()
  - [PropertyAccessor] System.DateTime get_IdleSince()
  - [PropertyAccessor] System.Int32 get_MaxIdleTime()
  - [PropertyAccessor] System.Void set_MaxIdleTime(System.Int32 value)
  - [PropertyAccessor] System.Int32 get_ReceiveBufferSize()
  - [PropertyAccessor] System.Void set_ReceiveBufferSize(System.Int32 value)
  - [PropertyAccessor] System.Boolean get_SupportsPipelining()
  - [Method] System.Boolean CloseConnectionGroup(System.String connectionGroupName)

class System.Net.ServicePointManager  [System.dll | kept 5/29, stripped 24]
  - [PropertyAccessor] static System.Void set_CheckCertificateRevocationList(System.Boolean value)
  - [PropertyAccessor] static System.Int32 get_DefaultConnectionLimit()
  - [PropertyAccessor] static System.Void set_DefaultConnectionLimit(System.Int32 value)
  - [PropertyAccessor] static System.Void set_DnsRefreshTimeout(System.Int32 value)
  - [PropertyAccessor] static System.Boolean get_EnableDnsRoundRobin()
  - [PropertyAccessor] static System.Void set_EnableDnsRoundRobin(System.Boolean value)
  - [PropertyAccessor] static System.Net.Security.EncryptionPolicy get_EncryptionPolicy()
  - [PropertyAccessor] static System.Boolean get_Expect100Continue()
  - [PropertyAccessor] static System.Void set_Expect100Continue(System.Boolean value)
  - [PropertyAccessor] static System.Int32 get_MaxServicePointIdleTime()
  - [PropertyAccessor] static System.Void set_MaxServicePointIdleTime(System.Int32 value)
  - [PropertyAccessor] static System.Int32 get_MaxServicePoints()
  - [PropertyAccessor] static System.Void set_MaxServicePoints(System.Int32 value)
  - [PropertyAccessor] static System.Boolean get_ReusePort()
  - [PropertyAccessor] static System.Void set_ReusePort(System.Boolean value)
  - [PropertyAccessor] static System.Void set_SecurityProtocol(System.Net.SecurityProtocolType value)
  - [PropertyAccessor] static System.Void set_ServerCertificateValidationCallback(System.Net.Security.RemoteCertificateValidationCallback value)
  - [PropertyAccessor] static System.Boolean get_UseNagleAlgorithm()
  - [PropertyAccessor] static System.Void set_UseNagleAlgorithm(System.Boolean value)
  - [Method] static System.Net.ServicePoint FindServicePoint(System.String uriString, System.Net.IWebProxy proxy)
  - [Method] static System.Net.ServicePoint FindServicePoint(System.Uri address)
  - [Method] static System.Void SetTcpKeepAlive(System.Boolean enabled, System.Int32 keepAliveTime, System.Int32 keepAliveInterval)
  - [ConstField] const System.Int32 DefaultNonPersistentConnectionLimit
  - [ConstField] const System.Int32 DefaultPersistentConnectionLimit

class System.Net.SocketAddress  [System.dll | kept 7/9, stripped 2]
  - [Ctor] .ctor(System.Net.Sockets.AddressFamily family)
  - [PropertyAccessor] System.Void set_Item(System.Int32 offset, System.Byte value)

class System.Net.TransportContext  [System.dll | kept 0/2, stripped 2]
  - [Ctor] .ctor()
  - [Method] System.Security.Authentication.ExtendedProtection.ChannelBinding GetChannelBinding(System.Security.Authentication.ExtendedProtection.ChannelBindingKind kind)

class System.Net.WebHeaderCollection  [System.dll | kept 17/33, stripped 16]
  - [PropertyAccessor] System.String get_Item(System.Net.HttpRequestHeader header)
  - [PropertyAccessor] System.Void set_Item(System.Net.HttpRequestHeader header, System.String value)
  - [PropertyAccessor] System.String get_Item(System.Net.HttpResponseHeader header)
  - [PropertyAccessor] System.Void set_Item(System.Net.HttpResponseHeader header, System.String value)
  - [PropertyAccessor] System.Collections.Specialized.NameObjectCollectionBase+KeysCollection get_Keys()
  - [Method] System.Void Add(System.Net.HttpRequestHeader header, System.String value)
  - [Method] System.Void Add(System.Net.HttpResponseHeader header, System.String value)
  - [Method] System.Void AddWithoutValidate(System.String headerName, System.String headerValue)
  - [Method] System.Void Clear()
  - [Method] System.String[] GetValues(System.Int32 index)
  - [Method] static System.Boolean IsRestricted(System.String headerName)
  - [Method] static System.Boolean IsRestricted(System.String headerName, System.Boolean response)
  - [Method] System.Void Remove(System.Net.HttpResponseHeader header)
  - [Method] System.Void Set(System.Net.HttpRequestHeader header, System.String value)
  - [Method] System.Void Set(System.Net.HttpResponseHeader header, System.String value)
  - [Method] System.Byte[] ToByteArray()

class System.Net.WebProxy  [System.dll | kept 10/26, stripped 16]
  - [Ctor] .ctor(System.String Address)
  - [Ctor] .ctor(System.String Address, System.Boolean BypassOnLocal)
  - [Ctor] .ctor(System.String Address, System.Boolean BypassOnLocal, System.String[] BypassList)
  - [Ctor] .ctor(System.String Address, System.Boolean BypassOnLocal, System.String[] BypassList, System.Net.ICredentials Credentials)
  - [Ctor] .ctor(System.String Host, System.Int32 Port)
  - [Ctor] .ctor(System.Uri Address)
  - [Ctor] .ctor(System.Uri Address, System.Boolean BypassOnLocal)
  - [Ctor] .ctor(System.Uri Address, System.Boolean BypassOnLocal, System.String[] BypassList)
  - [PropertyAccessor] System.Uri get_Address()
  - [PropertyAccessor] System.Void set_Address(System.Uri value)
  - [PropertyAccessor] System.Collections.ArrayList get_BypassArrayList()
  - [PropertyAccessor] System.String[] get_BypassList()
  - [PropertyAccessor] System.Void set_BypassList(System.String[] value)
  - [PropertyAccessor] System.Boolean get_BypassProxyOnLocal()
  - [PropertyAccessor] System.Void set_BypassProxyOnLocal(System.Boolean value)
  - [Method] static System.Net.WebProxy GetDefaultProxy()

```

### `System.Net.Cache`（1 个类型）

```text
class System.Net.Cache.RequestCachePolicy  [System.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor()

```

### `System.Net.NetworkInformation`（4 个类型）

```text
class System.Net.NetworkInformation.IPGlobalProperties  [System.dll | kept 3/22, stripped 19]
  - [PropertyAccessor] System.String get_DhcpScopeName()
  - [PropertyAccessor] System.String get_HostName()
  - [PropertyAccessor] System.Boolean get_IsWinsProxy()
  - [PropertyAccessor] System.Net.NetworkInformation.NetBiosNodeType get_NodeType()
  - [Method] System.IAsyncResult BeginGetUnicastAddresses(System.AsyncCallback callback, System.Object state)
  - [Method] System.Net.NetworkInformation.UnicastIPAddressInformationCollection EndGetUnicastAddresses(System.IAsyncResult asyncResult)
  - [Method] System.Net.NetworkInformation.TcpConnectionInformation[] GetActiveTcpConnections()
  - [Method] System.Net.IPEndPoint[] GetActiveTcpListeners()
  - [Method] System.Net.IPEndPoint[] GetActiveUdpListeners()
  - [Method] System.Net.NetworkInformation.IcmpV4Statistics GetIcmpV4Statistics()
  - [Method] System.Net.NetworkInformation.IcmpV6Statistics GetIcmpV6Statistics()
  - [Method] System.Net.NetworkInformation.IPGlobalStatistics GetIPv4GlobalStatistics()
  - [Method] System.Net.NetworkInformation.IPGlobalStatistics GetIPv6GlobalStatistics()
  - [Method] System.Net.NetworkInformation.TcpStatistics GetTcpIPv4Statistics()
  - [Method] System.Net.NetworkInformation.TcpStatistics GetTcpIPv6Statistics()
  - [Method] System.Net.NetworkInformation.UdpStatistics GetUdpIPv4Statistics()
  - [Method] System.Net.NetworkInformation.UdpStatistics GetUdpIPv6Statistics()
  - [Method] System.Net.NetworkInformation.UnicastIPAddressInformationCollection GetUnicastAddresses()
  - [Method] System.Threading.Tasks.Task`1<System.Net.NetworkInformation.UnicastIPAddressInformationCollection> GetUnicastAddressesAsync()

class System.Net.NetworkInformation.IPInterfaceProperties  [System.dll | kept 1/13, stripped 12]
  - [PropertyAccessor] System.Net.NetworkInformation.IPAddressInformationCollection get_AnycastAddresses()
  - [PropertyAccessor] System.Net.NetworkInformation.IPAddressCollection get_DhcpServerAddresses()
  - [PropertyAccessor] System.Net.NetworkInformation.IPAddressCollection get_DnsAddresses()
  - [PropertyAccessor] System.String get_DnsSuffix()
  - [PropertyAccessor] System.Net.NetworkInformation.GatewayIPAddressInformationCollection get_GatewayAddresses()
  - [PropertyAccessor] System.Boolean get_IsDnsEnabled()
  - [PropertyAccessor] System.Boolean get_IsDynamicDnsEnabled()
  - [PropertyAccessor] System.Net.NetworkInformation.MulticastIPAddressInformationCollection get_MulticastAddresses()
  - [PropertyAccessor] System.Net.NetworkInformation.UnicastIPAddressInformationCollection get_UnicastAddresses()
  - [PropertyAccessor] System.Net.NetworkInformation.IPAddressCollection get_WinsServersAddresses()
  - [Method] System.Net.NetworkInformation.IPv4InterfaceProperties GetIPv4Properties()
  - [Method] System.Net.NetworkInformation.IPv6InterfaceProperties GetIPv6Properties()

class System.Net.NetworkInformation.IPv4InterfaceStatistics  [System.dll | kept 1/13, stripped 12]
  - [PropertyAccessor] System.Int64 get_BytesReceived()
  - [PropertyAccessor] System.Int64 get_BytesSent()
  - [PropertyAccessor] System.Int64 get_IncomingPacketsDiscarded()
  - [PropertyAccessor] System.Int64 get_IncomingPacketsWithErrors()
  - [PropertyAccessor] System.Int64 get_IncomingUnknownProtocolPackets()
  - [PropertyAccessor] System.Int64 get_NonUnicastPacketsReceived()
  - [PropertyAccessor] System.Int64 get_NonUnicastPacketsSent()
  - [PropertyAccessor] System.Int64 get_OutgoingPacketsDiscarded()
  - [PropertyAccessor] System.Int64 get_OutgoingPacketsWithErrors()
  - [PropertyAccessor] System.Int64 get_OutputQueueLength()
  - [PropertyAccessor] System.Int64 get_UnicastPacketsReceived()
  - [PropertyAccessor] System.Int64 get_UnicastPacketsSent()

class System.Net.NetworkInformation.NetworkInterface  [System.dll | kept 4/18, stripped 14]
  - [PropertyAccessor] System.String get_Description()
  - [PropertyAccessor] System.String get_Id()
  - [PropertyAccessor] static System.Int32 get_IPv6LoopbackInterfaceIndex()
  - [PropertyAccessor] System.Boolean get_IsReceiveOnly()
  - [PropertyAccessor] static System.Int32 get_LoopbackInterfaceIndex()
  - [PropertyAccessor] System.String get_Name()
  - [PropertyAccessor] System.Int64 get_Speed()
  - [PropertyAccessor] System.Boolean get_SupportsMulticast()
  - [Method] System.Net.NetworkInformation.IPInterfaceProperties GetIPProperties()
  - [Method] System.Net.NetworkInformation.IPInterfaceStatistics GetIPStatistics()
  - [Method] System.Net.NetworkInformation.IPv4InterfaceStatistics GetIPv4Statistics()
  - [Method] static System.Boolean GetIsNetworkAvailable()
  - [Method] System.Net.NetworkInformation.PhysicalAddress GetPhysicalAddress()
  - [Method] System.Boolean Supports(System.Net.NetworkInformation.NetworkInterfaceComponent networkInterfaceComponent)

```

### `System.Net.Security`（4 个类型）

```text
class System.Net.Security.AuthenticatedStream  [System.dll | kept 4/9, stripped 5]
  - [PropertyAccessor] System.Boolean get_IsEncrypted()
  - [PropertyAccessor] System.Boolean get_IsMutuallyAuthenticated()
  - [PropertyAccessor] System.Boolean get_IsServer()
  - [PropertyAccessor] System.Boolean get_IsSigned()
  - [PropertyAccessor] System.Boolean get_LeaveInnerStreamOpen()

delegate System.Net.Security.LocalCertificateSelectionCallback  [System.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object sender, System.String targetHost, System.Security.Cryptography.X509Certificates.X509CertificateCollection localCertificates, System.Security.Cryptography.X509Certificates.X509Certificate remoteCertificate, System.String[] acceptableIssuers, System.AsyncCallback callback, System.Object object)
  - [Method] System.Security.Cryptography.X509Certificates.X509Certificate EndInvoke(System.IAsyncResult result)

delegate System.Net.Security.RemoteCertificateValidationCallback  [System.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object sender, System.Security.Cryptography.X509Certificates.X509Certificate certificate, System.Security.Cryptography.X509Certificates.X509Chain chain, System.Net.Security.SslPolicyErrors sslPolicyErrors, System.AsyncCallback callback, System.Object object)
  - [Method] System.Boolean EndInvoke(System.IAsyncResult result)

class System.Net.Security.SslStream  [System.dll | kept 31/57, stripped 26]
  - [Ctor] .ctor(System.IO.Stream innerStream, System.Boolean leaveInnerStreamOpen, System.Net.Security.RemoteCertificateValidationCallback userCertificateValidationCallback, System.Net.Security.LocalCertificateSelectionCallback userCertificateSelectionCallback, System.Net.Security.EncryptionPolicy encryptionPolicy)
  - [PropertyAccessor] System.Boolean get_CheckCertRevocationStatus()
  - [PropertyAccessor] System.Security.Authentication.CipherAlgorithmType get_CipherAlgorithm()
  - [PropertyAccessor] System.Int32 get_CipherStrength()
  - [PropertyAccessor] System.Security.Authentication.HashAlgorithmType get_HashAlgorithm()
  - [PropertyAccessor] System.Int32 get_HashStrength()
  - [PropertyAccessor] System.Boolean get_IsEncrypted()
  - [PropertyAccessor] System.Boolean get_IsMutuallyAuthenticated()
  - [PropertyAccessor] System.Boolean get_IsServer()
  - [PropertyAccessor] System.Boolean get_IsSigned()
  - [PropertyAccessor] System.Security.Authentication.ExchangeAlgorithmType get_KeyExchangeAlgorithm()
  - [PropertyAccessor] System.Int32 get_KeyExchangeStrength()
  - [PropertyAccessor] System.Security.Cryptography.X509Certificates.X509Certificate get_RemoteCertificate()
  - [PropertyAccessor] System.Security.Authentication.SslProtocols get_SslProtocol()
  - [PropertyAccessor] System.Net.TransportContext get_TransportContext()
  - [Method] System.Void AuthenticateAsClient(System.String targetHost)
  - [Method] System.Threading.Tasks.Task AuthenticateAsClientAsync(System.String targetHost)
  - [Method] System.Void AuthenticateAsServer(System.Security.Cryptography.X509Certificates.X509Certificate serverCertificate)
  - [Method] System.Void AuthenticateAsServer(System.Security.Cryptography.X509Certificates.X509Certificate serverCertificate, System.Boolean clientCertificateRequired, System.Security.Authentication.SslProtocols enabledSslProtocols, System.Boolean checkCertificateRevocation)
  - [Method] System.Threading.Tasks.Task AuthenticateAsServerAsync(System.Security.Cryptography.X509Certificates.X509Certificate serverCertificate)
  - [Method] System.Threading.Tasks.Task AuthenticateAsServerAsync(System.Security.Cryptography.X509Certificates.X509Certificate serverCertificate, System.Boolean clientCertificateRequired, System.Security.Authentication.SslProtocols enabledSslProtocols, System.Boolean checkCertificateRevocation)
  - [Method] System.IAsyncResult BeginAuthenticateAsClient(System.String targetHost, System.AsyncCallback asyncCallback, System.Object asyncState)
  - [Method] System.IAsyncResult BeginAuthenticateAsServer(System.Security.Cryptography.X509Certificates.X509Certificate serverCertificate, System.AsyncCallback asyncCallback, System.Object asyncState)
  - [Method] System.IAsyncResult BeginAuthenticateAsServer(System.Security.Cryptography.X509Certificates.X509Certificate serverCertificate, System.Boolean clientCertificateRequired, System.Security.Authentication.SslProtocols enabledSslProtocols, System.Boolean checkCertificateRevocation, System.AsyncCallback asyncCallback, System.Object asyncState)
  - [Method] System.Void EndAuthenticateAsServer(System.IAsyncResult asyncResult)
  - [Method] System.Void Write(System.Byte[] buffer)

```

### `System.Net.Sockets`（6 个类型）

```text
struct System.Net.Sockets.IPPacketInformation  [System.dll | kept 2/6, stripped 4]
  - [PropertyAccessor] System.Net.IPAddress get_Address()
  - [PropertyAccessor] System.Int32 get_Interface()
  - [Method] static System.Boolean op_Equality(System.Net.Sockets.IPPacketInformation packetInformation1, System.Net.Sockets.IPPacketInformation packetInformation2)
  - [Method] static System.Boolean op_Inequality(System.Net.Sockets.IPPacketInformation packetInformation1, System.Net.Sockets.IPPacketInformation packetInformation2)

class System.Net.Sockets.IPv6MulticastOption  [System.dll | kept 0/6, stripped 6]
  - [Ctor] .ctor(System.Net.IPAddress group)
  - [Ctor] .ctor(System.Net.IPAddress group, System.Int64 ifindex)
  - [PropertyAccessor] System.Net.IPAddress get_Group()
  - [PropertyAccessor] System.Void set_Group(System.Net.IPAddress value)
  - [PropertyAccessor] System.Int64 get_InterfaceIndex()
  - [PropertyAccessor] System.Void set_InterfaceIndex(System.Int64 value)

class System.Net.Sockets.MulticastOption  [System.dll | kept 0/9, stripped 9]
  - [Ctor] .ctor(System.Net.IPAddress group)
  - [Ctor] .ctor(System.Net.IPAddress group, System.Int32 interfaceIndex)
  - [Ctor] .ctor(System.Net.IPAddress group, System.Net.IPAddress mcint)
  - [PropertyAccessor] System.Net.IPAddress get_Group()
  - [PropertyAccessor] System.Void set_Group(System.Net.IPAddress value)
  - [PropertyAccessor] System.Int32 get_InterfaceIndex()
  - [PropertyAccessor] System.Void set_InterfaceIndex(System.Int32 value)
  - [PropertyAccessor] System.Net.IPAddress get_LocalAddress()
  - [PropertyAccessor] System.Void set_LocalAddress(System.Net.IPAddress value)

class System.Net.Sockets.NetworkStream  [System.dll | kept 27/34, stripped 7]
  - [Ctor] .ctor(System.Net.Sockets.Socket socket, System.IO.FileAccess access)
  - [PropertyAccessor] System.Boolean get_DataAvailable()
  - [PropertyAccessor] System.Boolean get_Readable()
  - [PropertyAccessor] System.Void set_Readable(System.Boolean value)
  - [PropertyAccessor] System.Net.Sockets.Socket get_Socket()
  - [PropertyAccessor] System.Boolean get_Writeable()
  - [PropertyAccessor] System.Void set_Writeable(System.Boolean value)

class System.Net.Sockets.SocketAsyncEventArgs  [System.dll | kept 25/36, stripped 11]
  - [PropertyAccessor] System.Exception get_ConnectByNameError()
  - [PropertyAccessor] System.Boolean get_DisconnectReuseSocket()
  - [PropertyAccessor] System.Void set_DisconnectReuseSocket(System.Boolean value)
  - [PropertyAccessor] System.Net.Sockets.IPPacketInformation get_ReceiveMessageFromPacketInfo()
  - [PropertyAccessor] System.Net.Sockets.SendPacketsElement[] get_SendPacketsElements()
  - [PropertyAccessor] System.Void set_SendPacketsElements(System.Net.Sockets.SendPacketsElement[] value)
  - [PropertyAccessor] System.Net.Sockets.TransmitFileOptions get_SendPacketsFlags()
  - [PropertyAccessor] System.Void set_SendPacketsFlags(System.Net.Sockets.TransmitFileOptions value)
  - [PropertyAccessor] System.Int32 get_SendPacketsSendSize()
  - [Method] System.Void SetBuffer(System.Byte[] buffer, System.Int32 offset, System.Int32 count)
  - [Method] System.Void SetBuffer(System.Int32 offset, System.Int32 count)

class System.Net.Sockets.TcpClient  [System.dll | kept 13/40, stripped 27]
  - [Ctor] .ctor(System.Net.IPEndPoint localEP)
  - [Ctor] .ctor(System.String hostname, System.Int32 port)
  - [PropertyAccessor] System.Boolean get_Active()
  - [PropertyAccessor] System.Void set_Active(System.Boolean value)
  - [PropertyAccessor] System.Int32 get_Available()
  - [PropertyAccessor] System.Boolean get_Connected()
  - [PropertyAccessor] System.Boolean get_ExclusiveAddressUse()
  - [PropertyAccessor] System.Void set_ExclusiveAddressUse(System.Boolean value)
  - [PropertyAccessor] System.Net.Sockets.LingerOption get_LingerState()
  - [PropertyAccessor] System.Void set_LingerState(System.Net.Sockets.LingerOption value)
  - [PropertyAccessor] System.Boolean get_NoDelay()
  - [PropertyAccessor] System.Void set_NoDelay(System.Boolean value)
  - [PropertyAccessor] System.Int32 get_ReceiveBufferSize()
  - [PropertyAccessor] System.Void set_ReceiveBufferSize(System.Int32 value)
  - [PropertyAccessor] System.Int32 get_ReceiveTimeout()
  - [PropertyAccessor] System.Void set_ReceiveTimeout(System.Int32 value)
  - [PropertyAccessor] System.Int32 get_SendBufferSize()
  - [PropertyAccessor] System.Void set_SendBufferSize(System.Int32 value)
  - [PropertyAccessor] System.Int32 get_SendTimeout()
  - [PropertyAccessor] System.Void set_SendTimeout(System.Int32 value)
  - [Method] System.IAsyncResult BeginConnect(System.Net.IPAddress address, System.Int32 port, System.AsyncCallback requestCallback, System.Object state)
  - [Method] System.IAsyncResult BeginConnect(System.Net.IPAddress[] addresses, System.Int32 port, System.AsyncCallback requestCallback, System.Object state)
  - [Method] System.Void Close()
  - [Method] System.Void Connect(System.Net.IPAddress address, System.Int32 port)
  - [Method] System.Void Connect(System.Net.IPAddress[] ipAddresses, System.Int32 port)
  - [Method] System.Threading.Tasks.Task ConnectAsync(System.Net.IPAddress address, System.Int32 port)
  - [Method] System.Threading.Tasks.Task ConnectAsync(System.Net.IPAddress[] addresses, System.Int32 port)

```

### `System.Net.WebSockets`（5 个类型）

```text
class System.Net.WebSockets.ClientWebSocket  [System.dll | kept 8/13, stripped 5]
  - [PropertyAccessor] System.Nullable`1<System.Net.WebSockets.WebSocketCloseStatus> get_CloseStatus()
  - [PropertyAccessor] System.String get_CloseStatusDescription()
  - [PropertyAccessor] System.Net.WebSockets.ClientWebSocketOptions get_Options()
  - [PropertyAccessor] System.String get_SubProtocol()
  - [Method] System.Threading.Tasks.Task CloseAsync(System.Net.WebSockets.WebSocketCloseStatus closeStatus, System.String statusDescription, System.Threading.CancellationToken cancellationToken)

class System.Net.WebSockets.ClientWebSocketOptions  [System.dll | kept 4/16, stripped 12]
  - [PropertyAccessor] System.Void set_ClientCertificates(System.Security.Cryptography.X509Certificates.X509CertificateCollection value)
  - [PropertyAccessor] System.Void set_Cookies(System.Net.CookieContainer value)
  - [PropertyAccessor] System.Net.ICredentials get_Credentials()
  - [PropertyAccessor] System.Void set_Credentials(System.Net.ICredentials value)
  - [PropertyAccessor] System.Void set_KeepAliveInterval(System.TimeSpan value)
  - [PropertyAccessor] System.Net.IWebProxy get_Proxy()
  - [PropertyAccessor] System.Boolean get_UseDefaultCredentials()
  - [PropertyAccessor] System.Void set_UseDefaultCredentials(System.Boolean value)
  - [Method] System.Void AddSubProtocol(System.String subProtocol)
  - [Method] System.Void SetBuffer(System.Int32 receiveBufferSize, System.Int32 sendBufferSize)
  - [Method] System.Void SetBuffer(System.Int32 receiveBufferSize, System.Int32 sendBufferSize, System.ArraySegment`1<System.Byte> buffer)
  - [Method] System.Void SetRequestHeader(System.String headerName, System.String headerValue)

class System.Net.WebSockets.WebSocket  [System.dll | kept 9/18, stripped 9]
  - [PropertyAccessor] System.Nullable`1<System.Net.WebSockets.WebSocketCloseStatus> get_CloseStatus()
  - [PropertyAccessor] System.String get_CloseStatusDescription()
  - [PropertyAccessor] System.String get_SubProtocol()
  - [Method] System.Threading.Tasks.Task CloseAsync(System.Net.WebSockets.WebSocketCloseStatus closeStatus, System.String statusDescription, System.Threading.CancellationToken cancellationToken)
  - [Method] static System.ArraySegment`1<System.Byte> CreateClientBuffer(System.Int32 receiveBufferSize, System.Int32 sendBufferSize)
  - [Method] static System.ArraySegment`1<System.Byte> CreateServerBuffer(System.Int32 receiveBufferSize)
  - [Method] static System.Boolean IsStateTerminal(System.Net.WebSockets.WebSocketState state)
  - [Method] static System.Void RegisterPrefixes()
  - [Method] static System.Void ThrowOnInvalidState(System.Net.WebSockets.WebSocketState state, System.Net.WebSockets.WebSocketState[] validStates)

class System.Net.WebSockets.WebSocketException  [System.dll | kept 11/17, stripped 6]
  - [Ctor] .ctor(System.Int32 nativeError, System.Exception innerException)
  - [Ctor] .ctor(System.Int32 nativeError, System.String message)
  - [Ctor] .ctor(System.Net.WebSockets.WebSocketError error, System.Int32 nativeError)
  - [Ctor] .ctor(System.Net.WebSockets.WebSocketError error, System.Int32 nativeError, System.Exception innerException)
  - [Ctor] .ctor(System.Net.WebSockets.WebSocketError error, System.Int32 nativeError, System.String message)
  - [Ctor] .ctor(System.Net.WebSockets.WebSocketError error, System.Int32 nativeError, System.String message, System.Exception innerException)

class System.Net.WebSockets.WebSocketReceiveResult  [System.dll | kept 4/7, stripped 3]
  - [PropertyAccessor] System.Nullable`1<System.Net.WebSockets.WebSocketCloseStatus> get_CloseStatus()
  - [PropertyAccessor] System.String get_CloseStatusDescription()
  - [PropertyAccessor] System.Net.WebSockets.WebSocketMessageType get_MessageType()

```

### `System.Numerics`（1 个类型）

```text
struct System.Numerics.BigInteger  [System.Numerics.dll | kept 58/120, stripped 62]
  - [PropertyAccessor] System.Boolean get_IsEven()
  - [PropertyAccessor] System.Boolean get_IsOne()
  - [PropertyAccessor] System.Boolean get_IsPowerOfTwo()
  - [PropertyAccessor] static System.Numerics.BigInteger get_One()
  - [PropertyAccessor] System.Int32 get_Sign()
  - [Method] static System.Numerics.BigInteger Abs(System.Numerics.BigInteger value)
  - [Method] static System.Numerics.BigInteger Add(System.Numerics.BigInteger left, System.Numerics.BigInteger right)
  - [Method] static System.Int32 Compare(System.Numerics.BigInteger left, System.Numerics.BigInteger right)
  - [Method] System.Int32 CompareTo(System.UInt64 other)
  - [Method] static System.Numerics.BigInteger Divide(System.Numerics.BigInteger dividend, System.Numerics.BigInteger divisor)
  - [Method] static System.Numerics.BigInteger DivRem(System.Numerics.BigInteger dividend, System.Numerics.BigInteger divisor, System.Numerics.BigInteger& remainder)
  - [Method] System.Boolean Equals(System.UInt64 other)
  - [Method] static System.Numerics.BigInteger GreatestCommonDivisor(System.Numerics.BigInteger left, System.Numerics.BigInteger right)
  - [Method] static System.Double Log(System.Numerics.BigInteger value)
  - [Method] static System.Double Log(System.Numerics.BigInteger value, System.Double baseValue)
  - [Method] static System.Double Log10(System.Numerics.BigInteger value)
  - [Method] static System.Numerics.BigInteger Max(System.Numerics.BigInteger left, System.Numerics.BigInteger right)
  - [Method] static System.Numerics.BigInteger Min(System.Numerics.BigInteger left, System.Numerics.BigInteger right)
  - [Method] static System.Numerics.BigInteger ModPow(System.Numerics.BigInteger value, System.Numerics.BigInteger exponent, System.Numerics.BigInteger modulus)
  - [Method] static System.Numerics.BigInteger Multiply(System.Numerics.BigInteger left, System.Numerics.BigInteger right)
  - [Method] static System.Numerics.BigInteger Negate(System.Numerics.BigInteger value)
  - [Method] static System.Numerics.BigInteger op_BitwiseAnd(System.Numerics.BigInteger left, System.Numerics.BigInteger right)
  - [Method] static System.Numerics.BigInteger op_BitwiseOr(System.Numerics.BigInteger left, System.Numerics.BigInteger right)
  - [Method] static System.Numerics.BigInteger op_Decrement(System.Numerics.BigInteger value)
  - [Method] static System.Boolean op_Equality(System.Int64 left, System.Numerics.BigInteger right)
  - [Method] static System.Boolean op_Equality(System.Numerics.BigInteger left, System.Numerics.BigInteger right)
  - [Method] static System.Boolean op_Equality(System.Numerics.BigInteger left, System.UInt64 right)
  - [Method] static System.Boolean op_Equality(System.UInt64 left, System.Numerics.BigInteger right)
  - [Method] static System.Numerics.BigInteger op_ExclusiveOr(System.Numerics.BigInteger left, System.Numerics.BigInteger right)
  - [Method] static System.Numerics.BigInteger op_Explicit(System.Decimal value)
  - [Method] static System.Numerics.BigInteger op_Explicit(System.Double value)
  - [Method] static System.Numerics.BigInteger op_Explicit(System.Single value)
  - [Method] static System.Boolean op_GreaterThan(System.Int64 left, System.Numerics.BigInteger right)
  - [Method] static System.Boolean op_GreaterThan(System.Numerics.BigInteger left, System.Int64 right)
  - [Method] static System.Boolean op_GreaterThan(System.Numerics.BigInteger left, System.Numerics.BigInteger right)
  - [Method] static System.Boolean op_GreaterThan(System.Numerics.BigInteger left, System.UInt64 right)
  - [Method] static System.Boolean op_GreaterThan(System.UInt64 left, System.Numerics.BigInteger right)
  - [Method] static System.Boolean op_GreaterThanOrEqual(System.Int64 left, System.Numerics.BigInteger right)
  - [Method] static System.Boolean op_GreaterThanOrEqual(System.Numerics.BigInteger left, System.Int64 right)
  - [Method] static System.Boolean op_GreaterThanOrEqual(System.Numerics.BigInteger left, System.Numerics.BigInteger right)
  - [Method] static System.Boolean op_GreaterThanOrEqual(System.Numerics.BigInteger left, System.UInt64 right)
  - [Method] static System.Boolean op_GreaterThanOrEqual(System.UInt64 left, System.Numerics.BigInteger right)
  - [Method] static System.Numerics.BigInteger op_Increment(System.Numerics.BigInteger value)
  - [Method] static System.Boolean op_Inequality(System.Int64 left, System.Numerics.BigInteger right)
  - [Method] static System.Boolean op_Inequality(System.Numerics.BigInteger left, System.UInt64 right)
  - [Method] static System.Boolean op_Inequality(System.UInt64 left, System.Numerics.BigInteger right)
  - [Method] static System.Boolean op_LessThan(System.Numerics.BigInteger left, System.Numerics.BigInteger right)
  - [Method] static System.Boolean op_LessThan(System.Numerics.BigInteger left, System.UInt64 right)
  - [Method] static System.Boolean op_LessThan(System.UInt64 left, System.Numerics.BigInteger right)
  - [Method] static System.Boolean op_LessThanOrEqual(System.Numerics.BigInteger left, System.UInt64 right)
  - [Method] static System.Boolean op_LessThanOrEqual(System.UInt64 left, System.Numerics.BigInteger right)
  - [Method] static System.Numerics.BigInteger op_Modulus(System.Numerics.BigInteger dividend, System.Numerics.BigInteger divisor)
  - [Method] static System.Numerics.BigInteger op_OnesComplement(System.Numerics.BigInteger value)
  - [Method] static System.Numerics.BigInteger op_UnaryPlus(System.Numerics.BigInteger value)
  - [Method] static System.Numerics.BigInteger Parse(System.String value)
  - [Method] static System.Numerics.BigInteger Parse(System.String value, System.Globalization.NumberStyles style)
  - [Method] static System.Numerics.BigInteger Pow(System.Numerics.BigInteger value, System.Int32 exponent)
  - [Method] static System.Numerics.BigInteger Remainder(System.Numerics.BigInteger dividend, System.Numerics.BigInteger divisor)
  - [Method] static System.Numerics.BigInteger Subtract(System.Numerics.BigInteger left, System.Numerics.BigInteger right)
  - [Method] System.String ToString(System.String format)
  - [Method] static System.Boolean TryParse(System.String value, System.Globalization.NumberStyles style, System.IFormatProvider provider, System.Numerics.BigInteger& result)
  - [Method] static System.Boolean TryParse(System.String value, System.Numerics.BigInteger& result)

```

### `System.Reflection`（35 个类型）

```text
class System.Reflection.AmbiguousMatchException  [mscorlib.dll | kept 2/3, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception inner)

class System.Reflection.Assembly  [mscorlib.dll | kept 31/74, stripped 43]
  - [PropertyAccessor] System.Collections.Generic.IEnumerable`1<System.Reflection.CustomAttributeData> get_CustomAttributes()
  - [PropertyAccessor] System.Collections.Generic.IEnumerable`1<System.Reflection.TypeInfo> get_DefinedTypes()
  - [PropertyAccessor] System.Reflection.MethodInfo get_EntryPoint()
  - [PropertyAccessor] System.String get_EscapedCodeBase()
  - [PropertyAccessor] System.Collections.Generic.IEnumerable`1<System.Type> get_ExportedTypes()
  - [PropertyAccessor] System.Boolean get_GlobalAssemblyCache()
  - [PropertyAccessor] System.Int64 get_HostContext()
  - [PropertyAccessor] System.String get_ImageRuntimeVersion()
  - [PropertyAccessor] System.Boolean get_IsDynamic()
  - [PropertyAccessor] System.Reflection.Module get_ManifestModule()
  - [PropertyAccessor] System.Collections.Generic.IEnumerable`1<System.Reflection.Module> get_Modules()
  - [PropertyAccessor] System.Boolean get_ReflectionOnly()
  - [PropertyAccessor] System.Security.SecurityRuleSet get_SecurityRuleSet()
  - [EventAccessor] System.Void add_ModuleResolve(System.Reflection.ModuleResolveEventHandler value)
  - [EventAccessor] System.Void remove_ModuleResolve(System.Reflection.ModuleResolveEventHandler value)
  - [Method] System.Object CreateInstance(System.String typeName)
  - [Method] System.Object CreateInstance(System.String typeName, System.Boolean ignoreCase)
  - [Method] System.Object CreateInstance(System.String typeName, System.Boolean ignoreCase, System.Reflection.BindingFlags bindingAttr, System.Reflection.Binder binder, System.Object[] args, System.Globalization.CultureInfo culture, System.Object[] activationAttributes)
  - [Method] static System.String CreateQualifiedName(System.String assemblyName, System.String typeName)
  - [Method] System.Collections.Generic.IList`1<System.Reflection.CustomAttributeData> GetCustomAttributesData()
  - [Method] System.Type[] GetExportedTypes()
  - [Method] System.IO.FileStream GetFile(System.String name)
  - [Method] System.IO.FileStream[] GetFiles()
  - [Method] System.IO.FileStream[] GetFiles(System.Boolean getResourceModules)
  - [Method] System.Reflection.Module[] GetLoadedModules()
  - [Method] System.Reflection.Module[] GetLoadedModules(System.Boolean getResourceModules)
  - [Method] System.Reflection.ManifestResourceInfo GetManifestResourceInfo(System.String resourceName)
  - [Method] System.String[] GetManifestResourceNames()
  - [Method] System.IO.Stream GetManifestResourceStream(System.String name)
  - [Method] System.IO.Stream GetManifestResourceStream(System.Type type, System.String name)
  - [Method] System.Reflection.Module[] GetModules()
  - [Method] System.Reflection.AssemblyName[] GetReferencedAssemblies()
  - [Method] System.Reflection.Assembly GetSatelliteAssembly(System.Globalization.CultureInfo culture)
  - [Method] System.Reflection.Assembly GetSatelliteAssembly(System.Globalization.CultureInfo culture, System.Version version)
  - [Method] System.Type GetType(System.String name, System.Boolean throwOnError)
  - [Method] static System.Reflection.Assembly Load(System.Byte[] rawAssembly, System.Byte[] rawSymbolStore)
  - [Method] static System.Reflection.Assembly LoadFile(System.String path)
  - [Method] static System.Reflection.Assembly LoadFrom(System.String assemblyFile)
  - [Method] System.Reflection.Module LoadModule(System.String moduleName, System.Byte[] rawModule)
  - [Method] System.Reflection.Module LoadModule(System.String moduleName, System.Byte[] rawModule, System.Byte[] rawSymbolStore)
  - [Method] static System.Reflection.Assembly ReflectionOnlyLoad(System.Byte[] rawAssembly)
  - [Method] static System.Reflection.Assembly ReflectionOnlyLoadFrom(System.String assemblyFile)
  - [Method] static System.Reflection.Assembly UnsafeLoadFrom(System.String assemblyFile)

class System.Reflection.AssemblyCompanyAttribute  [mscorlib.dll | kept 1/2, stripped 1]
  - [PropertyAccessor] System.String get_Company()

class System.Reflection.AssemblyConfigurationAttribute  [mscorlib.dll | kept 1/2, stripped 1]
  - [PropertyAccessor] System.String get_Configuration()

class System.Reflection.AssemblyCopyrightAttribute  [mscorlib.dll | kept 1/2, stripped 1]
  - [PropertyAccessor] System.String get_Copyright()

class System.Reflection.AssemblyDefaultAliasAttribute  [mscorlib.dll | kept 1/2, stripped 1]
  - [PropertyAccessor] System.String get_DefaultAlias()

class System.Reflection.AssemblyDelaySignAttribute  [mscorlib.dll | kept 1/2, stripped 1]
  - [PropertyAccessor] System.Boolean get_DelaySign()

class System.Reflection.AssemblyDescriptionAttribute  [mscorlib.dll | kept 1/2, stripped 1]
  - [PropertyAccessor] System.String get_Description()

class System.Reflection.AssemblyFileVersionAttribute  [mscorlib.dll | kept 1/2, stripped 1]
  - [PropertyAccessor] System.String get_Version()

class System.Reflection.AssemblyInformationalVersionAttribute  [mscorlib.dll | kept 1/2, stripped 1]
  - [PropertyAccessor] System.String get_InformationalVersion()

class System.Reflection.AssemblyKeyFileAttribute  [mscorlib.dll | kept 1/2, stripped 1]
  - [PropertyAccessor] System.String get_KeyFile()

class System.Reflection.AssemblyMetadataAttribute  [mscorlib.dll | kept 1/3, stripped 2]
  - [PropertyAccessor] System.String get_Key()
  - [PropertyAccessor] System.String get_Value()

class System.Reflection.AssemblyName  [mscorlib.dll | kept 16/36, stripped 20]
  - [PropertyAccessor] System.Void set_CodeBase(System.String value)
  - [PropertyAccessor] System.Void set_ContentType(System.Reflection.AssemblyContentType value)
  - [PropertyAccessor] System.Void set_CultureInfo(System.Globalization.CultureInfo value)
  - [PropertyAccessor] System.String get_CultureName()
  - [PropertyAccessor] System.Void set_CultureName(System.String value)
  - [PropertyAccessor] System.String get_EscapedCodeBase()
  - [PropertyAccessor] System.Void set_Flags(System.Reflection.AssemblyNameFlags value)
  - [PropertyAccessor] System.Configuration.Assemblies.AssemblyHashAlgorithm get_HashAlgorithm()
  - [PropertyAccessor] System.Void set_HashAlgorithm(System.Configuration.Assemblies.AssemblyHashAlgorithm value)
  - [PropertyAccessor] System.Reflection.StrongNameKeyPair get_KeyPair()
  - [PropertyAccessor] System.Void set_KeyPair(System.Reflection.StrongNameKeyPair value)
  - [PropertyAccessor] System.Reflection.ProcessorArchitecture get_ProcessorArchitecture()
  - [PropertyAccessor] System.Void set_ProcessorArchitecture(System.Reflection.ProcessorArchitecture value)
  - [PropertyAccessor] System.Configuration.Assemblies.AssemblyVersionCompatibility get_VersionCompatibility()
  - [PropertyAccessor] System.Void set_VersionCompatibility(System.Configuration.Assemblies.AssemblyVersionCompatibility value)
  - [Method] static System.Reflection.AssemblyName GetAssemblyName(System.String assemblyFile)
  - [Method] System.Byte[] GetPublicKey()
  - [Method] static System.Boolean ReferenceMatchesDefinition(System.Reflection.AssemblyName reference, System.Reflection.AssemblyName definition)
  - [Method] System.Void SetPublicKey(System.Byte[] publicKey)
  - [Method] System.Void SetPublicKeyToken(System.Byte[] publicKeyToken)

class System.Reflection.AssemblyProductAttribute  [mscorlib.dll | kept 1/2, stripped 1]
  - [PropertyAccessor] System.String get_Product()

class System.Reflection.AssemblyTitleAttribute  [mscorlib.dll | kept 1/2, stripped 1]
  - [PropertyAccessor] System.String get_Title()

class System.Reflection.AssemblyTrademarkAttribute  [mscorlib.dll | kept 1/2, stripped 1]
  - [PropertyAccessor] System.String get_Trademark()

class System.Reflection.CustomAttributeExtensions  [mscorlib.dll | kept 10/36, stripped 26]
  - [Method] static System.Attribute GetCustomAttribute(System.Reflection.Module element, System.Type attributeType)
  - [Method] static System.Attribute GetCustomAttribute(System.Reflection.ParameterInfo element, System.Type attributeType)
  - [Method] static System.Attribute GetCustomAttribute(System.Reflection.ParameterInfo element, System.Type attributeType, System.Boolean inherit)
  - [Method] static !!0 GetCustomAttribute<T>(System.Reflection.Module element)
  - [Method] static !!0 GetCustomAttribute<T>(System.Reflection.ParameterInfo element)
  - [Method] static !!0 GetCustomAttribute<T>(System.Reflection.ParameterInfo element, System.Boolean inherit)
  - [Method] static System.Collections.Generic.IEnumerable`1<System.Attribute> GetCustomAttributes(System.Reflection.Assembly element)
  - [Method] static System.Collections.Generic.IEnumerable`1<System.Attribute> GetCustomAttributes(System.Reflection.Assembly element, System.Type attributeType)
  - [Method] static System.Collections.Generic.IEnumerable`1<System.Attribute> GetCustomAttributes(System.Reflection.MemberInfo element, System.Boolean inherit)
  - [Method] static System.Collections.Generic.IEnumerable`1<System.Attribute> GetCustomAttributes(System.Reflection.MemberInfo element, System.Type attributeType, System.Boolean inherit)
  - [Method] static System.Collections.Generic.IEnumerable`1<System.Attribute> GetCustomAttributes(System.Reflection.Module element)
  - [Method] static System.Collections.Generic.IEnumerable`1<System.Attribute> GetCustomAttributes(System.Reflection.Module element, System.Type attributeType)
  - [Method] static System.Collections.Generic.IEnumerable`1<System.Attribute> GetCustomAttributes(System.Reflection.ParameterInfo element)
  - [Method] static System.Collections.Generic.IEnumerable`1<System.Attribute> GetCustomAttributes(System.Reflection.ParameterInfo element, System.Boolean inherit)
  - [Method] static System.Collections.Generic.IEnumerable`1<System.Attribute> GetCustomAttributes(System.Reflection.ParameterInfo element, System.Type attributeType)
  - [Method] static System.Collections.Generic.IEnumerable`1<System.Attribute> GetCustomAttributes(System.Reflection.ParameterInfo element, System.Type attributeType, System.Boolean inherit)
  - [Method] static System.Collections.Generic.IEnumerable`1<!!0> GetCustomAttributes<T>(System.Reflection.Assembly element)
  - [Method] static System.Collections.Generic.IEnumerable`1<!!0> GetCustomAttributes<T>(System.Reflection.MemberInfo element, System.Boolean inherit)
  - [Method] static System.Collections.Generic.IEnumerable`1<!!0> GetCustomAttributes<T>(System.Reflection.Module element)
  - [Method] static System.Collections.Generic.IEnumerable`1<!!0> GetCustomAttributes<T>(System.Reflection.ParameterInfo element)
  - [Method] static System.Collections.Generic.IEnumerable`1<!!0> GetCustomAttributes<T>(System.Reflection.ParameterInfo element, System.Boolean inherit)
  - [Method] static System.Boolean IsDefined(System.Reflection.Assembly element, System.Type attributeType)
  - [Method] static System.Boolean IsDefined(System.Reflection.MemberInfo element, System.Type attributeType, System.Boolean inherit)
  - [Method] static System.Boolean IsDefined(System.Reflection.Module element, System.Type attributeType)
  - [Method] static System.Boolean IsDefined(System.Reflection.ParameterInfo element, System.Type attributeType)
  - [Method] static System.Boolean IsDefined(System.Reflection.ParameterInfo element, System.Type attributeType, System.Boolean inherit)

class System.Reflection.EventInfo  [mscorlib.dll | kept 10/23, stripped 13]
  - [PropertyAccessor] System.Reflection.MethodInfo get_AddMethod()
  - [PropertyAccessor] System.Reflection.EventAttributes get_Attributes()
  - [PropertyAccessor] System.Boolean get_IsMulticast()
  - [PropertyAccessor] System.Boolean get_IsSpecialName()
  - [PropertyAccessor] System.Reflection.MethodInfo get_RaiseMethod()
  - [PropertyAccessor] System.Reflection.MethodInfo get_RemoveMethod()
  - [Method] System.Void AddEventHandler(System.Object target, System.Delegate handler)
  - [Method] System.Reflection.MethodInfo GetAddMethod()
  - [Method] System.Reflection.MethodInfo[] GetOtherMethods()
  - [Method] System.Reflection.MethodInfo[] GetOtherMethods(System.Boolean nonPublic)
  - [Method] System.Reflection.MethodInfo GetRaiseMethod()
  - [Method] System.Reflection.MethodInfo GetRemoveMethod()
  - [Method] System.Void RemoveEventHandler(System.Object target, System.Delegate handler)

class System.Reflection.ExceptionHandlingClause  [mscorlib.dll | kept 2/9, stripped 7]
  - [PropertyAccessor] System.Type get_CatchType()
  - [PropertyAccessor] System.Int32 get_FilterOffset()
  - [PropertyAccessor] System.Reflection.ExceptionHandlingClauseOptions get_Flags()
  - [PropertyAccessor] System.Int32 get_HandlerLength()
  - [PropertyAccessor] System.Int32 get_HandlerOffset()
  - [PropertyAccessor] System.Int32 get_TryLength()
  - [PropertyAccessor] System.Int32 get_TryOffset()

interface System.Reflection.IReflect  [mscorlib.dll | kept 0/12, stripped 12]
  - [PropertyAccessor] System.Type get_UnderlyingSystemType()
  - [Method] System.Reflection.FieldInfo GetField(System.String name, System.Reflection.BindingFlags bindingAttr)
  - [Method] System.Reflection.FieldInfo[] GetFields(System.Reflection.BindingFlags bindingAttr)
  - [Method] System.Reflection.MemberInfo[] GetMember(System.String name, System.Reflection.BindingFlags bindingAttr)
  - [Method] System.Reflection.MemberInfo[] GetMembers(System.Reflection.BindingFlags bindingAttr)
  - [Method] System.Reflection.MethodInfo GetMethod(System.String name, System.Reflection.BindingFlags bindingAttr)
  - [Method] System.Reflection.MethodInfo GetMethod(System.String name, System.Reflection.BindingFlags bindingAttr, System.Reflection.Binder binder, System.Type[] types, System.Reflection.ParameterModifier[] modifiers)
  - [Method] System.Reflection.MethodInfo[] GetMethods(System.Reflection.BindingFlags bindingAttr)
  - [Method] System.Reflection.PropertyInfo[] GetProperties(System.Reflection.BindingFlags bindingAttr)
  - [Method] System.Reflection.PropertyInfo GetProperty(System.String name, System.Reflection.BindingFlags bindingAttr)
  - [Method] System.Reflection.PropertyInfo GetProperty(System.String name, System.Reflection.BindingFlags bindingAttr, System.Reflection.Binder binder, System.Type returnType, System.Type[] types, System.Reflection.ParameterModifier[] modifiers)
  - [Method] System.Object InvokeMember(System.String name, System.Reflection.BindingFlags invokeAttr, System.Reflection.Binder binder, System.Object target, System.Object[] args, System.Reflection.ParameterModifier[] modifiers, System.Globalization.CultureInfo culture, System.String[] namedParameters)

class System.Reflection.LocalVariableInfo  [mscorlib.dll | kept 2/5, stripped 3]
  - [PropertyAccessor] System.Boolean get_IsPinned()
  - [PropertyAccessor] System.Int32 get_LocalIndex()
  - [PropertyAccessor] System.Type get_LocalType()

delegate System.Reflection.MemberFilter  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Reflection.MemberInfo m, System.Object filterCriteria, System.AsyncCallback callback, System.Object object)
  - [Method] System.Boolean EndInvoke(System.IAsyncResult result)

class System.Reflection.MethodBody  [mscorlib.dll | kept 1/7, stripped 6]
  - [PropertyAccessor] System.Collections.Generic.IList`1<System.Reflection.ExceptionHandlingClause> get_ExceptionHandlingClauses()
  - [PropertyAccessor] System.Boolean get_InitLocals()
  - [PropertyAccessor] System.Int32 get_LocalSignatureMetadataToken()
  - [PropertyAccessor] System.Collections.Generic.IList`1<System.Reflection.LocalVariableInfo> get_LocalVariables()
  - [PropertyAccessor] System.Int32 get_MaxStackSize()
  - [Method] System.Byte[] GetILAsByteArray()

class System.Reflection.Module  [mscorlib.dll | kept 16/49, stripped 33]
  - [PropertyAccessor] System.Collections.Generic.IEnumerable`1<System.Reflection.CustomAttributeData> get_CustomAttributes()
  - [PropertyAccessor] System.String get_FullyQualifiedName()
  - [PropertyAccessor] System.Int32 get_MDStreamVersion()
  - [PropertyAccessor] System.Int32 get_MetadataToken()
  - [PropertyAccessor] System.String get_Name()
  - [Method] System.Type[] FindTypes(System.Reflection.TypeFilter filter, System.Object filterCriteria)
  - [Method] System.Collections.Generic.IList`1<System.Reflection.CustomAttributeData> GetCustomAttributesData()
  - [Method] System.Reflection.FieldInfo GetField(System.String name)
  - [Method] System.Reflection.FieldInfo GetField(System.String name, System.Reflection.BindingFlags bindingAttr)
  - [Method] System.Reflection.FieldInfo[] GetFields()
  - [Method] System.Reflection.FieldInfo[] GetFields(System.Reflection.BindingFlags bindingFlags)
  - [Method] System.Reflection.MethodInfo GetMethod(System.String name)
  - [Method] System.Reflection.MethodInfo GetMethod(System.String name, System.Reflection.BindingFlags bindingAttr, System.Reflection.Binder binder, System.Reflection.CallingConventions callConvention, System.Type[] types, System.Reflection.ParameterModifier[] modifiers)
  - [Method] System.Reflection.MethodInfo GetMethod(System.String name, System.Type[] types)
  - [Method] System.Reflection.MethodInfo GetMethodImpl(System.String name, System.Reflection.BindingFlags bindingAttr, System.Reflection.Binder binder, System.Reflection.CallingConventions callConvention, System.Type[] types, System.Reflection.ParameterModifier[] modifiers)
  - [Method] System.Reflection.MethodInfo[] GetMethods()
  - [Method] System.Reflection.MethodInfo[] GetMethods(System.Reflection.BindingFlags bindingFlags)
  - [Method] System.Void GetPEKind(System.Reflection.PortableExecutableKinds& peKind, System.Reflection.ImageFileMachine& machine)
  - [Method] System.Type GetType(System.String className)
  - [Method] System.Type GetType(System.String className, System.Boolean ignoreCase)
  - [Method] System.Type GetType(System.String className, System.Boolean throwOnError, System.Boolean ignoreCase)
  - [Method] System.Type[] GetTypes()
  - [Method] static System.Boolean op_Inequality(System.Reflection.Module left, System.Reflection.Module right)
  - [Method] System.Reflection.FieldInfo ResolveField(System.Int32 metadataToken)
  - [Method] System.Reflection.FieldInfo ResolveField(System.Int32 metadataToken, System.Type[] genericTypeArguments, System.Type[] genericMethodArguments)
  - [Method] System.Reflection.MemberInfo ResolveMember(System.Int32 metadataToken)
  - [Method] System.Reflection.MemberInfo ResolveMember(System.Int32 metadataToken, System.Type[] genericTypeArguments, System.Type[] genericMethodArguments)
  - [Method] System.Reflection.MethodBase ResolveMethod(System.Int32 metadataToken)
  - [Method] System.Reflection.MethodBase ResolveMethod(System.Int32 metadataToken, System.Type[] genericTypeArguments, System.Type[] genericMethodArguments)
  - [Method] System.Byte[] ResolveSignature(System.Int32 metadataToken)
  - [Method] System.String ResolveString(System.Int32 metadataToken)
  - [Method] System.Type ResolveType(System.Int32 metadataToken)
  - [Method] System.Type ResolveType(System.Int32 metadataToken, System.Type[] genericTypeArguments, System.Type[] genericMethodArguments)

class System.Reflection.ParameterInfo  [mscorlib.dll | kept 21/30, stripped 9]
  - [PropertyAccessor] System.Collections.Generic.IEnumerable`1<System.Reflection.CustomAttributeData> get_CustomAttributes()
  - [PropertyAccessor] System.Boolean get_HasDefaultValue()
  - [PropertyAccessor] System.Boolean get_IsLcid()
  - [PropertyAccessor] System.Boolean get_IsRetval()
  - [PropertyAccessor] System.Int32 get_MetadataToken()
  - [PropertyAccessor] System.Object get_RawDefaultValue()
  - [Method] System.Collections.Generic.IList`1<System.Reflection.CustomAttributeData> GetCustomAttributesData()
  - [Method] System.Type[] GetOptionalCustomModifiers()
  - [Method] System.Type[] GetRequiredCustomModifiers()

struct System.Reflection.ParameterModifier  [mscorlib.dll | kept 0/3, stripped 3]
  - [Ctor] .ctor(System.Int32 parameterCount)
  - [PropertyAccessor] System.Boolean get_Item(System.Int32 index)
  - [PropertyAccessor] System.Void set_Item(System.Int32 index, System.Boolean value)

class System.Reflection.Pointer  [mscorlib.dll | kept 1/2, stripped 1]
  - [Method] static System.Void* Unbox(System.Object ptr)

class System.Reflection.PropertyInfo  [mscorlib.dll | kept 21/30, stripped 9]
  - [PropertyAccessor] System.Reflection.PropertyAttributes get_Attributes()
  - [PropertyAccessor] System.Boolean get_IsSpecialName()
  - [PropertyAccessor] System.Reflection.MethodInfo get_SetMethod()
  - [Method] System.Reflection.MethodInfo[] GetAccessors()
  - [Method] System.Reflection.MethodInfo[] GetAccessors(System.Boolean nonPublic)
  - [Method] System.Object GetConstantValue()
  - [Method] System.Type[] GetOptionalCustomModifiers()
  - [Method] System.Object GetRawConstantValue()
  - [Method] System.Type[] GetRequiredCustomModifiers()

class System.Reflection.ReflectionTypeLoadException  [mscorlib.dll | kept 3/5, stripped 2]
  - [Ctor] .ctor(System.Type[] classes, System.Exception[] exceptions, System.String message)
  - [PropertyAccessor] System.Type[] get_Types()

class System.Reflection.RuntimeReflectionExtensions  [mscorlib.dll | kept 2/11, stripped 9]
  - [Method] static System.Reflection.MethodInfo GetMethodInfo(System.Delegate del)
  - [Method] static System.Reflection.MethodInfo GetRuntimeBaseDefinition(System.Reflection.MethodInfo method)
  - [Method] static System.Reflection.EventInfo GetRuntimeEvent(System.Type type, System.String name)
  - [Method] static System.Collections.Generic.IEnumerable`1<System.Reflection.EventInfo> GetRuntimeEvents(System.Type type)
  - [Method] static System.Reflection.FieldInfo GetRuntimeField(System.Type type, System.String name)
  - [Method] static System.Collections.Generic.IEnumerable`1<System.Reflection.FieldInfo> GetRuntimeFields(System.Type type)
  - [Method] static System.Reflection.InterfaceMapping GetRuntimeInterfaceMap(System.Reflection.TypeInfo typeInfo, System.Type interfaceType)
  - [Method] static System.Collections.Generic.IEnumerable`1<System.Reflection.MethodInfo> GetRuntimeMethods(System.Type type)
  - [Method] static System.Collections.Generic.IEnumerable`1<System.Reflection.PropertyInfo> GetRuntimeProperties(System.Type type)

class System.Reflection.StrongNameKeyPair  [mscorlib.dll | kept 1/5, stripped 4]
  - [Ctor] .ctor(System.Byte[] keyPairArray)
  - [Ctor] .ctor(System.IO.FileStream keyPairFile)
  - [Ctor] .ctor(System.String keyPairContainer)
  - [PropertyAccessor] System.Byte[] get_PublicKey()

class System.Reflection.TargetParameterCountException  [mscorlib.dll | kept 2/3, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception inner)

class System.Reflection.TypeDelegator  [mscorlib.dll | kept 45/47, stripped 2]
  - [Ctor] .ctor()
  - [Method] System.Boolean IsAssignableFrom(System.Reflection.TypeInfo typeInfo)

delegate System.Reflection.TypeFilter  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Type m, System.Object filterCriteria, System.AsyncCallback callback, System.Object object)
  - [Method] System.Boolean EndInvoke(System.IAsyncResult result)

class System.Reflection.TypeInfo  [mscorlib.dll | kept 4/17, stripped 13]
  - [PropertyAccessor] System.Collections.Generic.IEnumerable`1<System.Reflection.ConstructorInfo> get_DeclaredConstructors()
  - [PropertyAccessor] System.Collections.Generic.IEnumerable`1<System.Reflection.EventInfo> get_DeclaredEvents()
  - [PropertyAccessor] System.Collections.Generic.IEnumerable`1<System.Reflection.MemberInfo> get_DeclaredMembers()
  - [PropertyAccessor] System.Collections.Generic.IEnumerable`1<System.Reflection.MethodInfo> get_DeclaredMethods()
  - [PropertyAccessor] System.Collections.Generic.IEnumerable`1<System.Reflection.TypeInfo> get_DeclaredNestedTypes()
  - [PropertyAccessor] System.Collections.Generic.IEnumerable`1<System.Reflection.PropertyInfo> get_DeclaredProperties()
  - [PropertyAccessor] System.Type[] get_GenericTypeParameters()
  - [Method] System.Type AsType()
  - [Method] System.Reflection.EventInfo GetDeclaredEvent(System.String name)
  - [Method] System.Reflection.FieldInfo GetDeclaredField(System.String name)
  - [Method] System.Collections.Generic.IEnumerable`1<System.Reflection.MethodInfo> GetDeclaredMethods(System.String name)
  - [Method] System.Reflection.TypeInfo GetDeclaredNestedType(System.String name)
  - [Method] System.Boolean IsAssignableFrom(System.Reflection.TypeInfo typeInfo)

```

### `System.Resources`（6 个类型）

```text
class System.Resources.MissingManifestResourceException  [mscorlib.dll | kept 2/4, stripped 2]
  - [Ctor] .ctor(System.String message)
  - [Ctor] .ctor(System.String message, System.Exception inner)

class System.Resources.NeutralResourcesLanguageAttribute  [mscorlib.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String cultureName, System.Resources.UltimateResourceFallbackLocation location)

class System.Resources.ResourceManager  [mscorlib.dll | kept 4/26, stripped 22]
  - [Ctor] .ctor(System.String baseName, System.Reflection.Assembly assembly)
  - [Ctor] .ctor(System.String baseName, System.Reflection.Assembly assembly, System.Type usingResourceSet)
  - [Ctor] .ctor(System.Type resourceSource)
  - [PropertyAccessor] System.String get_BaseName()
  - [PropertyAccessor] System.Resources.UltimateResourceFallbackLocation get_FallbackLocation()
  - [PropertyAccessor] System.Void set_FallbackLocation(System.Resources.UltimateResourceFallbackLocation value)
  - [PropertyAccessor] System.Boolean get_IgnoreCase()
  - [PropertyAccessor] System.Void set_IgnoreCase(System.Boolean value)
  - [PropertyAccessor] System.Type get_ResourceSetType()
  - [Method] static System.Resources.ResourceManager CreateFileBasedResourceManager(System.String baseName, System.String resourceDir, System.Type usingResourceSet)
  - [Method] static System.Globalization.CultureInfo GetNeutralResourcesLanguage(System.Reflection.Assembly a)
  - [Method] System.Object GetObject(System.String name)
  - [Method] System.Object GetObject(System.String name, System.Globalization.CultureInfo culture)
  - [Method] System.String GetResourceFileName(System.Globalization.CultureInfo culture)
  - [Method] System.Resources.ResourceSet GetResourceSet(System.Globalization.CultureInfo culture, System.Boolean createIfNotExists, System.Boolean tryParents)
  - [Method] static System.Version GetSatelliteContractVersion(System.Reflection.Assembly a)
  - [Method] System.IO.UnmanagedMemoryStream GetStream(System.String name)
  - [Method] System.IO.UnmanagedMemoryStream GetStream(System.String name, System.Globalization.CultureInfo culture)
  - [Method] System.String GetString(System.String name)
  - [Method] System.String GetString(System.String name, System.Globalization.CultureInfo culture)
  - [Method] System.Resources.ResourceSet InternalGetResourceSet(System.Globalization.CultureInfo culture, System.Boolean createIfNotExists, System.Boolean tryParents)
  - [Method] System.Void ReleaseAllResources()

class System.Resources.ResourceReader  [mscorlib.dll | kept 3/6, stripped 3]
  - [Ctor] .ctor(System.IO.Stream stream)
  - [Ctor] .ctor(System.String fileName)
  - [Method] System.Void GetResourceData(System.String resourceName, System.String& resourceType, System.Byte[]& resourceData)

class System.Resources.ResourceSet  [mscorlib.dll | kept 8/15, stripped 7]
  - [Ctor] .ctor(System.IO.Stream stream)
  - [Ctor] .ctor(System.Resources.IResourceReader reader)
  - [Ctor] .ctor(System.String fileName)
  - [Method] System.Void Close()
  - [Method] System.Type GetDefaultReader()
  - [Method] System.Type GetDefaultWriter()
  - [Method] System.Void ReadResources()

class System.Resources.SatelliteContractVersionAttribute  [mscorlib.dll | kept 1/2, stripped 1]
  - [PropertyAccessor] System.String get_Version()

```

### `System.Runtime.CompilerServices`（13 个类型）

```text
struct System.Runtime.CompilerServices.AsyncTaskMethodBuilder  [mscorlib.dll | kept 7/8, stripped 1]
  - [Method] System.Void AwaitOnCompleted<TAwaiter, TStateMachine>(!!0& awaiter, !!1& stateMachine)

class System.Runtime.CompilerServices.CallSite  [System.Core.dll | kept 1/2, stripped 1]
  - [Method] static System.Runtime.CompilerServices.CallSite Create(System.Type delegateType, System.Runtime.CompilerServices.CallSiteBinder binder)

class System.Runtime.CompilerServices.ConditionalWeakTable`2  [mscorlib.dll | kept 5/6, stripped 1]
  - [Method] !1 GetOrCreateValue(!0 key)

delegate System.Runtime.CompilerServices.ConditionalWeakTable`2+CreateValueCallback  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(!0 key, System.AsyncCallback callback, System.Object object)
  - [Method] !1 EndInvoke(System.IAsyncResult result)

class System.Runtime.CompilerServices.DateTimeConstantAttribute  [mscorlib.dll | kept 1/2, stripped 1]
  - [Ctor] .ctor(System.Int64 ticks)

class System.Runtime.CompilerServices.DecimalConstantAttribute  [mscorlib.dll | kept 2/3, stripped 1]
  - [Ctor] .ctor(System.Byte scale, System.Byte sign, System.Int32 hi, System.Int32 mid, System.Int32 low)

class System.Runtime.CompilerServices.DefaultDependencyAttribute  [mscorlib.dll | kept 1/2, stripped 1]
  - [PropertyAccessor] System.Runtime.CompilerServices.LoadHint get_LoadHint()

class System.Runtime.CompilerServices.DependencyAttribute  [mscorlib.dll | kept 1/3, stripped 2]
  - [PropertyAccessor] System.String get_DependentAssembly()
  - [PropertyAccessor] System.Runtime.CompilerServices.LoadHint get_LoadHint()

interface System.Runtime.CompilerServices.IRuntimeVariables  [System.Core.dll | kept 0/3, stripped 3]
  - [PropertyAccessor] System.Int32 get_Count()
  - [PropertyAccessor] System.Object get_Item(System.Int32 index)
  - [PropertyAccessor] System.Void set_Item(System.Int32 index, System.Object value)

class System.Runtime.CompilerServices.InternalsVisibleToAttribute  [mscorlib.dll | kept 2/4, stripped 2]
  - [PropertyAccessor] System.Boolean get_AllInternalsVisible()
  - [PropertyAccessor] System.String get_AssemblyName()

class System.Runtime.CompilerServices.ReadOnlyCollectionBuilder`1  [System.Core.dll | kept 17/21, stripped 4]
  - [Ctor] .ctor(System.Collections.Generic.IEnumerable`1<!0> collection)
  - [PropertyAccessor] System.Int32 get_Capacity()
  - [Method] System.Void Reverse()
  - [Method] System.Void Reverse(System.Int32 index, System.Int32 count)

delegate System.Runtime.CompilerServices.RuntimeHelpers+CleanupCode  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object userData, System.Boolean exceptionThrown, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

delegate System.Runtime.CompilerServices.RuntimeHelpers+TryCode  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object userData, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

```

### `System.Runtime.ConstrainedExecution`（1 个类型）

```text
class System.Runtime.ConstrainedExecution.ReliabilityContractAttribute  [mscorlib.dll | kept 1/3, stripped 2]
  - [PropertyAccessor] System.Runtime.ConstrainedExecution.Cer get_Cer()
  - [PropertyAccessor] System.Runtime.ConstrainedExecution.Consistency get_ConsistencyGuarantee()

```

### `System.Runtime.ExceptionServices`（1 个类型）

```text
class System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs  [mscorlib.dll | kept 0/2, stripped 2]
  - [Ctor] .ctor(System.Exception exception)
  - [PropertyAccessor] System.Exception get_Exception()

```

### `System.Runtime.InteropServices`（20 个类型）

```text
class System.Runtime.InteropServices.BStrWrapper  [mscorlib.dll | kept 1/3, stripped 2]
  - [Ctor] .ctor(System.Object value)
  - [Ctor] .ctor(System.String value)

class System.Runtime.InteropServices.COMException  [mscorlib.dll | kept 4/6, stripped 2]
  - [Ctor] .ctor(System.String message)
  - [Ctor] .ctor(System.String message, System.Exception inner)

class System.Runtime.InteropServices.ClassInterfaceAttribute  [mscorlib.dll | kept 1/3, stripped 2]
  - [Ctor] .ctor(System.Int16 classInterfaceType)
  - [PropertyAccessor] System.Runtime.InteropServices.ClassInterfaceType get_Value()

class System.Runtime.InteropServices.ComCompatibleVersionAttribute  [mscorlib.dll | kept 1/5, stripped 4]
  - [PropertyAccessor] System.Int32 get_BuildNumber()
  - [PropertyAccessor] System.Int32 get_MajorVersion()
  - [PropertyAccessor] System.Int32 get_MinorVersion()
  - [PropertyAccessor] System.Int32 get_RevisionNumber()

class System.Runtime.InteropServices.ComDefaultInterfaceAttribute  [mscorlib.dll | kept 1/2, stripped 1]
  - [PropertyAccessor] System.Type get_Value()

class System.Runtime.InteropServices.DefaultDllImportSearchPathsAttribute  [mscorlib.dll | kept 1/2, stripped 1]
  - [PropertyAccessor] System.Runtime.InteropServices.DllImportSearchPath get_Paths()

class System.Runtime.InteropServices.ErrorWrapper  [mscorlib.dll | kept 0/4, stripped 4]
  - [Ctor] .ctor(System.Exception e)
  - [Ctor] .ctor(System.Int32 errorCode)
  - [Ctor] .ctor(System.Object errorCode)
  - [PropertyAccessor] System.Int32 get_ErrorCode()

class System.Runtime.InteropServices.FieldOffsetAttribute  [mscorlib.dll | kept 1/2, stripped 1]
  - [PropertyAccessor] System.Int32 get_Value()

struct System.Runtime.InteropServices.GCHandle  [mscorlib.dll | kept 14/15, stripped 1]
  - [Method] static System.Boolean op_Inequality(System.Runtime.InteropServices.GCHandle a, System.Runtime.InteropServices.GCHandle b)

class System.Runtime.InteropServices.GuidAttribute  [mscorlib.dll | kept 1/2, stripped 1]
  - [PropertyAccessor] System.String get_Value()

struct System.Runtime.InteropServices.HandleRef  [mscorlib.dll | kept 2/5, stripped 3]
  - [PropertyAccessor] System.Object get_Wrapper()
  - [Method] static System.IntPtr op_Explicit(System.Runtime.InteropServices.HandleRef value)
  - [Method] static System.IntPtr ToIntPtr(System.Runtime.InteropServices.HandleRef value)

class System.Runtime.InteropServices.InterfaceTypeAttribute  [mscorlib.dll | kept 1/3, stripped 2]
  - [Ctor] .ctor(System.Int16 interfaceType)
  - [PropertyAccessor] System.Runtime.InteropServices.ComInterfaceType get_Value()

class System.Runtime.InteropServices.InvalidComObjectException  [mscorlib.dll | kept 2/4, stripped 2]
  - [Ctor] .ctor(System.String message)
  - [Ctor] .ctor(System.String message, System.Exception inner)

class System.Runtime.InteropServices.InvalidOleVariantTypeException  [mscorlib.dll | kept 2/4, stripped 2]
  - [Ctor] .ctor(System.String message)
  - [Ctor] .ctor(System.String message, System.Exception inner)

class System.Runtime.InteropServices.MarshalAsAttribute  [mscorlib.dll | kept 11/12, stripped 1]
  - [Ctor] .ctor(System.Int16 unmanagedType)

class System.Runtime.InteropServices.MarshalDirectiveException  [mscorlib.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception inner)

class System.Runtime.InteropServices.SafeArrayTypeMismatchException  [mscorlib.dll | kept 2/4, stripped 2]
  - [Ctor] .ctor(System.String message)
  - [Ctor] .ctor(System.String message, System.Exception inner)

class System.Runtime.InteropServices.SafeBuffer  [mscorlib.dll | kept 2/11, stripped 9]
  - [Ctor] .ctor(System.Boolean ownsHandle)
  - [PropertyAccessor] System.UInt64 get_ByteLength()
  - [Method] System.Void Initialize(System.UInt32 numElements, System.UInt32 sizeOfEachElement)
  - [Method] System.Void Initialize(System.UInt64 numBytes)
  - [Method] System.Void Initialize<T>(System.UInt32 numElements)
  - [Method] !!0 Read<T>(System.UInt64 byteOffset)
  - [Method] System.Void ReadArray<T>(System.UInt64 byteOffset, !!0[] array, System.Int32 index, System.Int32 count)
  - [Method] System.Void Write<T>(System.UInt64 byteOffset, !!0 value)
  - [Method] System.Void WriteArray<T>(System.UInt64 byteOffset, !!0[] array, System.Int32 index, System.Int32 count)

class System.Runtime.InteropServices.StructLayoutAttribute  [mscorlib.dll | kept 3/6, stripped 3]
  - [Ctor] .ctor(System.Int16 layoutKind)
  - [Ctor] .ctor(System.Runtime.InteropServices.LayoutKind layoutKind)
  - [PropertyAccessor] System.Runtime.InteropServices.LayoutKind get_Value()

class System.Runtime.InteropServices.UnmanagedFunctionPointerAttribute  [mscorlib.dll | kept 1/6, stripped 5]
  - [PropertyAccessor] System.Runtime.InteropServices.CallingConvention get_CallingConvention()
  - [Field] System.Boolean BestFitMapping
  - [Field] System.Runtime.InteropServices.CharSet CharSet
  - [Field] System.Boolean SetLastError
  - [Field] System.Boolean ThrowOnUnmappableChar

```

### `System.Runtime.InteropServices.ComTypes`（2 个类型）

```text
interface System.Runtime.InteropServices.ComTypes.ITypeInfo  [mscorlib.dll | kept 0/19, stripped 19]
  - [Method] System.Void AddressOfMember(System.Int32 memid, System.Runtime.InteropServices.ComTypes.INVOKEKIND invKind, System.IntPtr& ppv)
  - [Method] System.Void CreateInstance(System.Object pUnkOuter, System.Guid& riid, System.Object& ppvObj)
  - [Method] System.Void GetContainingTypeLib(System.Runtime.InteropServices.ComTypes.ITypeLib& ppTLB, System.Int32& pIndex)
  - [Method] System.Void GetDllEntry(System.Int32 memid, System.Runtime.InteropServices.ComTypes.INVOKEKIND invKind, System.IntPtr pBstrDllName, System.IntPtr pBstrName, System.IntPtr pwOrdinal)
  - [Method] System.Void GetDocumentation(System.Int32 index, System.String& strName, System.String& strDocString, System.Int32& dwHelpContext, System.String& strHelpFile)
  - [Method] System.Void GetFuncDesc(System.Int32 index, System.IntPtr& ppFuncDesc)
  - [Method] System.Void GetIDsOfNames(System.String[] rgszNames, System.Int32 cNames, System.Int32[] pMemId)
  - [Method] System.Void GetImplTypeFlags(System.Int32 index, System.Runtime.InteropServices.ComTypes.IMPLTYPEFLAGS& pImplTypeFlags)
  - [Method] System.Void GetMops(System.Int32 memid, System.String& pBstrMops)
  - [Method] System.Void GetNames(System.Int32 memid, System.String[] rgBstrNames, System.Int32 cMaxNames, System.Int32& pcNames)
  - [Method] System.Void GetRefTypeInfo(System.Int32 hRef, System.Runtime.InteropServices.ComTypes.ITypeInfo& ppTI)
  - [Method] System.Void GetRefTypeOfImplType(System.Int32 index, System.Int32& href)
  - [Method] System.Void GetTypeAttr(System.IntPtr& ppTypeAttr)
  - [Method] System.Void GetTypeComp(System.Runtime.InteropServices.ComTypes.ITypeComp& ppTComp)
  - [Method] System.Void GetVarDesc(System.Int32 index, System.IntPtr& ppVarDesc)
  - [Method] System.Void Invoke(System.Object pvInstance, System.Int32 memid, System.Int16 wFlags, System.Runtime.InteropServices.ComTypes.DISPPARAMS& pDispParams, System.IntPtr pVarResult, System.IntPtr pExcepInfo, System.Int32& puArgErr)
  - [Method] System.Void ReleaseFuncDesc(System.IntPtr pFuncDesc)
  - [Method] System.Void ReleaseTypeAttr(System.IntPtr pTypeAttr)
  - [Method] System.Void ReleaseVarDesc(System.IntPtr pVarDesc)

interface System.Runtime.InteropServices.ComTypes.ITypeLib  [mscorlib.dll | kept 0/10, stripped 10]
  - [Method] System.Void FindName(System.String szNameBuf, System.Int32 lHashVal, System.Runtime.InteropServices.ComTypes.ITypeInfo[] ppTInfo, System.Int32[] rgMemId, System.Int16& pcFound)
  - [Method] System.Void GetDocumentation(System.Int32 index, System.String& strName, System.String& strDocString, System.Int32& dwHelpContext, System.String& strHelpFile)
  - [Method] System.Void GetLibAttr(System.IntPtr& ppTLibAttr)
  - [Method] System.Void GetTypeComp(System.Runtime.InteropServices.ComTypes.ITypeComp& ppTComp)
  - [Method] System.Void GetTypeInfo(System.Int32 index, System.Runtime.InteropServices.ComTypes.ITypeInfo& ppTI)
  - [Method] System.Int32 GetTypeInfoCount()
  - [Method] System.Void GetTypeInfoOfGuid(System.Guid& guid, System.Runtime.InteropServices.ComTypes.ITypeInfo& ppTInfo)
  - [Method] System.Void GetTypeInfoType(System.Int32 index, System.Runtime.InteropServices.ComTypes.TYPEKIND& pTKind)
  - [Method] System.Boolean IsName(System.String szNameBuf, System.Int32 lHashVal)
  - [Method] System.Void ReleaseTLibAttr(System.IntPtr pTLibAttr)

```

### `System.Runtime.Serialization`（13 个类型）

```text
class System.Runtime.Serialization.DataContractAttribute  [System.Runtime.Serialization.dll | kept 1/10, stripped 9]
  - [Ctor] .ctor()
  - [PropertyAccessor] System.Boolean get_IsNameSetExplicitly()
  - [PropertyAccessor] System.Boolean get_IsNamespaceSetExplicitly()
  - [PropertyAccessor] System.Void set_IsReference(System.Boolean value)
  - [PropertyAccessor] System.Boolean get_IsReferenceSetExplicitly()
  - [PropertyAccessor] System.String get_Name()
  - [PropertyAccessor] System.Void set_Name(System.String value)
  - [PropertyAccessor] System.String get_Namespace()
  - [PropertyAccessor] System.Void set_Namespace(System.String value)

class System.Runtime.Serialization.DataMemberAttribute  [System.Runtime.Serialization.dll | kept 4/10, stripped 6]
  - [Ctor] .ctor()
  - [PropertyAccessor] System.Void set_EmitDefaultValue(System.Boolean value)
  - [PropertyAccessor] System.Boolean get_IsNameSetExplicitly()
  - [PropertyAccessor] System.Void set_IsRequired(System.Boolean value)
  - [PropertyAccessor] System.Void set_Name(System.String value)
  - [PropertyAccessor] System.Void set_Order(System.Int32 value)

class System.Runtime.Serialization.EnumMemberAttribute  [System.Runtime.Serialization.dll | kept 1/4, stripped 3]
  - [Ctor] .ctor()
  - [PropertyAccessor] System.Boolean get_IsValueSetExplicitly()
  - [PropertyAccessor] System.Void set_Value(System.String value)

class System.Runtime.Serialization.FormatterConverter  [mscorlib.dll | kept 7/18, stripped 11]
  - [Method] System.Object Convert(System.Object value, System.TypeCode typeCode)
  - [Method] System.Byte ToByte(System.Object value)
  - [Method] System.Char ToChar(System.Object value)
  - [Method] System.DateTime ToDateTime(System.Object value)
  - [Method] System.Decimal ToDecimal(System.Object value)
  - [Method] System.Double ToDouble(System.Object value)
  - [Method] System.Int16 ToInt16(System.Object value)
  - [Method] System.SByte ToSByte(System.Object value)
  - [Method] System.UInt16 ToUInt16(System.Object value)
  - [Method] System.UInt32 ToUInt32(System.Object value)
  - [Method] System.UInt64 ToUInt64(System.Object value)

class System.Runtime.Serialization.FormatterServices  [mscorlib.dll | kept 5/9, stripped 4]
  - [Method] static System.Void CheckTypeSecurity(System.Type t, System.Runtime.Serialization.Formatters.TypeFilterLevel securityLevel)
  - [Method] static System.Object GetSafeUninitializedObject(System.Type type)
  - [Method] static System.Reflection.MemberInfo[] GetSerializableMembers(System.Type type)
  - [Method] static System.Runtime.Serialization.ISerializationSurrogate GetSurrogateForCyclicalReference(System.Runtime.Serialization.ISerializationSurrogate innerSurrogate)

interface System.Runtime.Serialization.IFormatterConverter  [mscorlib.dll | kept 6/17, stripped 11]
  - [Method] System.Object Convert(System.Object value, System.TypeCode typeCode)
  - [Method] System.Byte ToByte(System.Object value)
  - [Method] System.Char ToChar(System.Object value)
  - [Method] System.DateTime ToDateTime(System.Object value)
  - [Method] System.Decimal ToDecimal(System.Object value)
  - [Method] System.Double ToDouble(System.Object value)
  - [Method] System.Int16 ToInt16(System.Object value)
  - [Method] System.SByte ToSByte(System.Object value)
  - [Method] System.UInt16 ToUInt16(System.Object value)
  - [Method] System.UInt32 ToUInt32(System.Object value)
  - [Method] System.UInt64 ToUInt64(System.Object value)

interface System.Runtime.Serialization.ISurrogateSelector  [mscorlib.dll | kept 1/3, stripped 2]
  - [Method] System.Void ChainSelector(System.Runtime.Serialization.ISurrogateSelector selector)
  - [Method] System.Runtime.Serialization.ISurrogateSelector GetNextSelector()

class System.Runtime.Serialization.IgnoreDataMemberAttribute  [System.Runtime.Serialization.dll | kept 0/1, stripped 1]
  - [Ctor] .ctor()

class System.Runtime.Serialization.ObjectManager  [mscorlib.dll | kept 8/13, stripped 5]
  - [Ctor] .ctor(System.Runtime.Serialization.ISurrogateSelector selector, System.Runtime.Serialization.StreamingContext context)
  - [Method] System.Void RecordArrayElementFixup(System.Int64 arrayToBeFixed, System.Int32 index, System.Int64 objectRequired)
  - [Method] System.Void RegisterObject(System.Object obj, System.Int64 objectID)
  - [Method] System.Void RegisterObject(System.Object obj, System.Int64 objectID, System.Runtime.Serialization.SerializationInfo info)
  - [Method] System.Void RegisterObject(System.Object obj, System.Int64 objectID, System.Runtime.Serialization.SerializationInfo info, System.Int64 idOfContainingObj, System.Reflection.MemberInfo member)

class System.Runtime.Serialization.OptionalFieldAttribute  [mscorlib.dll | kept 2/3, stripped 1]
  - [PropertyAccessor] System.Int32 get_VersionAdded()

class System.Runtime.Serialization.SafeSerializationEventArgs  [mscorlib.dll | kept 0/2, stripped 2]
  - [PropertyAccessor] System.Runtime.Serialization.StreamingContext get_StreamingContext()
  - [Method] System.Void AddSerializedState(System.Runtime.Serialization.ISafeSerializationData serializedState)

struct System.Runtime.Serialization.SerializationEntry  [mscorlib.dll | kept 2/3, stripped 1]
  - [PropertyAccessor] System.Type get_ObjectType()

class System.Runtime.Serialization.SerializationInfo  [mscorlib.dll | kept 26/44, stripped 18]
  - [PropertyAccessor] System.Void set_AssemblyName(System.String value)
  - [PropertyAccessor] System.Void set_FullTypeName(System.String value)
  - [Method] System.Void AddValue(System.String name, System.Char value)
  - [Method] System.Void AddValue(System.String name, System.Decimal value)
  - [Method] System.Void AddValue(System.String name, System.Double value)
  - [Method] System.Void AddValue(System.String name, System.SByte value)
  - [Method] System.Void AddValue(System.String name, System.UInt16 value)
  - [Method] System.Void AddValue(System.String name, System.UInt32 value)
  - [Method] System.Byte GetByte(System.String name)
  - [Method] System.Char GetChar(System.String name)
  - [Method] System.DateTime GetDateTime(System.String name)
  - [Method] System.Decimal GetDecimal(System.String name)
  - [Method] System.Double GetDouble(System.String name)
  - [Method] System.Int16 GetInt16(System.String name)
  - [Method] System.SByte GetSByte(System.String name)
  - [Method] System.UInt16 GetUInt16(System.String name)
  - [Method] System.UInt32 GetUInt32(System.String name)
  - [Method] System.UInt64 GetUInt64(System.String name)

```

### `System.Runtime.Serialization.Formatters.Binary`（1 个类型）

```text
class System.Runtime.Serialization.Formatters.Binary.BinaryFormatter  [mscorlib.dll | kept 6/16, stripped 10]
  - [PropertyAccessor] System.Runtime.Serialization.Formatters.FormatterAssemblyStyle get_AssemblyFormat()
  - [PropertyAccessor] System.Runtime.Serialization.SerializationBinder get_Binder()
  - [PropertyAccessor] System.Void set_Binder(System.Runtime.Serialization.SerializationBinder value)
  - [PropertyAccessor] System.Runtime.Serialization.StreamingContext get_Context()
  - [PropertyAccessor] System.Void set_Context(System.Runtime.Serialization.StreamingContext value)
  - [PropertyAccessor] System.Runtime.Serialization.Formatters.TypeFilterLevel get_FilterLevel()
  - [PropertyAccessor] System.Void set_FilterLevel(System.Runtime.Serialization.Formatters.TypeFilterLevel value)
  - [PropertyAccessor] System.Runtime.Serialization.ISurrogateSelector get_SurrogateSelector()
  - [PropertyAccessor] System.Runtime.Serialization.Formatters.FormatterTypeStyle get_TypeFormat()
  - [PropertyAccessor] System.Void set_TypeFormat(System.Runtime.Serialization.Formatters.FormatterTypeStyle value)

```

### `System.Runtime.Versioning`（1 个类型）

```text
class System.Runtime.Versioning.TargetFrameworkAttribute  [mscorlib.dll | kept 2/4, stripped 2]
  - [PropertyAccessor] System.String get_FrameworkDisplayName()
  - [PropertyAccessor] System.String get_FrameworkName()

```

### `System.Security`（6 个类型）

```text
interface System.Security.IPermission  [mscorlib.dll | kept 2/5, stripped 3]
  - [Method] System.Security.IPermission Copy()
  - [Method] System.Security.IPermission Intersect(System.Security.IPermission target)
  - [Method] System.Security.IPermission Union(System.Security.IPermission target)

interface System.Security.ISecurityEncodable  [mscorlib.dll | kept 1/2, stripped 1]
  - [Method] System.Void FromXml(System.Security.SecurityElement e)

class System.Security.SecureString  [mscorlib.dll | kept 4/12, stripped 8]
  - [Method] System.Void AppendChar(System.Char c)
  - [Method] System.Void Clear()
  - [Method] System.Security.SecureString Copy()
  - [Method] System.Void InsertAt(System.Int32 index, System.Char c)
  - [Method] System.Boolean IsReadOnly()
  - [Method] System.Void MakeReadOnly()
  - [Method] System.Void RemoveAt(System.Int32 index)
  - [Method] System.Void SetAt(System.Int32 index, System.Char c)

class System.Security.SecurityElement  [mscorlib.dll | kept 14/24, stripped 10]
  - [PropertyAccessor] System.Collections.Hashtable get_Attributes()
  - [PropertyAccessor] System.Void set_Attributes(System.Collections.Hashtable value)
  - [PropertyAccessor] System.Void set_Children(System.Collections.ArrayList value)
  - [PropertyAccessor] System.Void set_Tag(System.String value)
  - [PropertyAccessor] System.String get_Text()
  - [Method] System.String Attribute(System.String name)
  - [Method] System.Security.SecurityElement Copy()
  - [Method] System.Boolean Equal(System.Security.SecurityElement other)
  - [Method] static System.Security.SecurityElement FromString(System.String xml)
  - [Method] System.String SearchForTextOfTag(System.String tag)

class System.Security.SecurityException  [mscorlib.dll | kept 6/28, stripped 22]
  - [Ctor] .ctor(System.String message, System.Type type)
  - [Ctor] .ctor(System.String message, System.Type type, System.String state)
  - [PropertyAccessor] System.Object get_Demanded()
  - [PropertyAccessor] System.Void set_Demanded(System.Object value)
  - [PropertyAccessor] System.Object get_DenySetInstance()
  - [PropertyAccessor] System.Void set_DenySetInstance(System.Object value)
  - [PropertyAccessor] System.Reflection.AssemblyName get_FailedAssemblyInfo()
  - [PropertyAccessor] System.Void set_FailedAssemblyInfo(System.Reflection.AssemblyName value)
  - [PropertyAccessor] System.String get_GrantedSet()
  - [PropertyAccessor] System.Void set_GrantedSet(System.String value)
  - [PropertyAccessor] System.Reflection.MethodInfo get_Method()
  - [PropertyAccessor] System.Void set_Method(System.Reflection.MethodInfo value)
  - [PropertyAccessor] System.String get_PermissionState()
  - [PropertyAccessor] System.Void set_PermissionState(System.String value)
  - [PropertyAccessor] System.Type get_PermissionType()
  - [PropertyAccessor] System.Void set_PermissionType(System.Type value)
  - [PropertyAccessor] System.Object get_PermitOnlySetInstance()
  - [PropertyAccessor] System.Void set_PermitOnlySetInstance(System.Object value)
  - [PropertyAccessor] System.String get_RefusedSet()
  - [PropertyAccessor] System.Void set_RefusedSet(System.String value)
  - [PropertyAccessor] System.String get_Url()
  - [PropertyAccessor] System.Void set_Url(System.String value)

class System.Security.VerificationException  [mscorlib.dll | kept 2/4, stripped 2]
  - [Ctor] .ctor(System.String message)
  - [Ctor] .ctor(System.String message, System.Exception innerException)

```

### `System.Security.Claims`（3 个类型）

```text
class System.Security.Claims.Claim  [mscorlib.dll | kept 8/22, stripped 14]
  - [Ctor] .ctor(System.IO.BinaryReader reader)
  - [Ctor] .ctor(System.IO.BinaryReader reader, System.Security.Claims.ClaimsIdentity subject)
  - [Ctor] .ctor(System.Security.Claims.Claim other)
  - [Ctor] .ctor(System.String type, System.String value)
  - [Ctor] .ctor(System.String type, System.String value, System.String valueType)
  - [Ctor] .ctor(System.String type, System.String value, System.String valueType, System.String issuer)
  - [Ctor] .ctor(System.String type, System.String value, System.String valueType, System.String issuer, System.String originalIssuer)
  - [PropertyAccessor] System.Byte[] get_CustomSerializationData()
  - [PropertyAccessor] System.String get_Issuer()
  - [PropertyAccessor] System.String get_OriginalIssuer()
  - [PropertyAccessor] System.String get_ValueType()
  - [Method] System.Security.Claims.Claim Clone()
  - [Method] System.Void WriteTo(System.IO.BinaryWriter writer)
  - [Method] System.Void WriteTo(System.IO.BinaryWriter writer, System.Byte[] userData)

class System.Security.Claims.ClaimsIdentity  [mscorlib.dll | kept 15/44, stripped 29]
  - [Ctor] .ctor(System.Collections.Generic.IEnumerable`1<System.Security.Claims.Claim> claims, System.String authenticationType)
  - [Ctor] .ctor(System.Collections.Generic.IEnumerable`1<System.Security.Claims.Claim> claims, System.String authenticationType, System.String nameType, System.String roleType)
  - [Ctor] .ctor(System.IO.BinaryReader reader)
  - [Ctor] .ctor(System.Runtime.Serialization.SerializationInfo info)
  - [Ctor] .ctor(System.Security.Principal.IIdentity identity)
  - [Ctor] .ctor(System.Security.Principal.IIdentity identity, System.Collections.Generic.IEnumerable`1<System.Security.Claims.Claim> claims)
  - [Ctor] .ctor(System.String authenticationType)
  - [Ctor] .ctor(System.String authenticationType, System.String nameType, System.String roleType)
  - [PropertyAccessor] System.Object get_BootstrapContext()
  - [PropertyAccessor] System.Void set_BootstrapContext(System.Object value)
  - [PropertyAccessor] System.Byte[] get_CustomSerializationData()
  - [PropertyAccessor] System.Boolean get_IsAuthenticated()
  - [PropertyAccessor] System.String get_Label()
  - [PropertyAccessor] System.Void set_Label(System.String value)
  - [PropertyAccessor] System.String get_RoleClaimType()
  - [Method] System.Void AddClaims(System.Collections.Generic.IEnumerable`1<System.Security.Claims.Claim> claims)
  - [Method] System.Security.Claims.Claim CreateClaim(System.IO.BinaryReader reader)
  - [Method] System.Collections.Generic.IEnumerable`1<System.Security.Claims.Claim> FindAll(System.Predicate`1<System.Security.Claims.Claim> match)
  - [Method] System.Collections.Generic.IEnumerable`1<System.Security.Claims.Claim> FindAll(System.String type)
  - [Method] System.Security.Claims.Claim FindFirst(System.Predicate`1<System.Security.Claims.Claim> match)
  - [Method] System.Boolean HasClaim(System.Predicate`1<System.Security.Claims.Claim> match)
  - [Method] System.Boolean HasClaim(System.String type, System.String value)
  - [Method] System.Void RemoveClaim(System.Security.Claims.Claim claim)
  - [Method] System.Boolean TryRemoveClaim(System.Security.Claims.Claim claim)
  - [Method] System.Void WriteTo(System.IO.BinaryWriter writer)
  - [Method] System.Void WriteTo(System.IO.BinaryWriter writer, System.Byte[] userData)
  - [ConstField] const System.String DefaultIssuer
  - [ConstField] const System.String DefaultNameClaimType
  - [ConstField] const System.String DefaultRoleClaimType

class System.Security.Claims.ClaimsPrincipal  [mscorlib.dll | kept 4/29, stripped 25]
  - [Ctor] .ctor(System.Collections.Generic.IEnumerable`1<System.Security.Claims.ClaimsIdentity> identities)
  - [Ctor] .ctor(System.IO.BinaryReader reader)
  - [Ctor] .ctor(System.Security.Principal.IIdentity identity)
  - [Ctor] .ctor(System.Security.Principal.IPrincipal principal)
  - [PropertyAccessor] System.Collections.Generic.IEnumerable`1<System.Security.Claims.Claim> get_Claims()
  - [PropertyAccessor] static System.Void set_ClaimsPrincipalSelector(System.Func`1<System.Security.Claims.ClaimsPrincipal> value)
  - [PropertyAccessor] static System.Security.Claims.ClaimsPrincipal get_Current()
  - [PropertyAccessor] System.Byte[] get_CustomSerializationData()
  - [PropertyAccessor] System.Collections.Generic.IEnumerable`1<System.Security.Claims.ClaimsIdentity> get_Identities()
  - [PropertyAccessor] static System.Func`2<System.Collections.Generic.IEnumerable`1<System.Security.Claims.ClaimsIdentity>,System.Security.Claims.ClaimsIdentity> get_PrimaryIdentitySelector()
  - [PropertyAccessor] static System.Void set_PrimaryIdentitySelector(System.Func`2<System.Collections.Generic.IEnumerable`1<System.Security.Claims.ClaimsIdentity>,System.Security.Claims.ClaimsIdentity> value)
  - [Method] System.Void AddIdentities(System.Collections.Generic.IEnumerable`1<System.Security.Claims.ClaimsIdentity> identities)
  - [Method] System.Void AddIdentity(System.Security.Claims.ClaimsIdentity identity)
  - [Method] System.Security.Claims.ClaimsPrincipal Clone()
  - [Method] System.Security.Claims.ClaimsIdentity CreateClaimsIdentity(System.IO.BinaryReader reader)
  - [Method] System.Collections.Generic.IEnumerable`1<System.Security.Claims.Claim> FindAll(System.Predicate`1<System.Security.Claims.Claim> match)
  - [Method] System.Collections.Generic.IEnumerable`1<System.Security.Claims.Claim> FindAll(System.String type)
  - [Method] System.Security.Claims.Claim FindFirst(System.Predicate`1<System.Security.Claims.Claim> match)
  - [Method] System.Security.Claims.Claim FindFirst(System.String type)
  - [Method] System.Void GetObjectData(System.Runtime.Serialization.SerializationInfo info, System.Runtime.Serialization.StreamingContext context)
  - [Method] System.Boolean HasClaim(System.Predicate`1<System.Security.Claims.Claim> match)
  - [Method] System.Boolean HasClaim(System.String type, System.String value)
  - [Method] System.Boolean IsInRole(System.String role)
  - [Method] System.Void WriteTo(System.IO.BinaryWriter writer)
  - [Method] System.Void WriteTo(System.IO.BinaryWriter writer, System.Byte[] userData)

```

### `System.Security.Cryptography`（37 个类型）

```text
class System.Security.Cryptography.AesManaged  [System.Core.dll | kept 19/20, stripped 1]
  - [PropertyAccessor] System.Void set_FeedbackSize(System.Int32 value)

class System.Security.Cryptography.AsnEncodedData  [System.dll | kept 10/11, stripped 1]
  - [Ctor] .ctor(System.Byte[] rawData)

class System.Security.Cryptography.AsymmetricAlgorithm  [mscorlib.dll | kept 10/15, stripped 5]
  - [PropertyAccessor] System.String get_KeyExchangeAlgorithm()
  - [PropertyAccessor] System.Security.Cryptography.KeySizes[] get_LegalKeySizes()
  - [PropertyAccessor] System.String get_SignatureAlgorithm()
  - [Method] static System.Security.Cryptography.AsymmetricAlgorithm Create()
  - [Method] static System.Security.Cryptography.AsymmetricAlgorithm Create(System.String algName)

class System.Security.Cryptography.AsymmetricSignatureDeformatter  [mscorlib.dll | kept 4/5, stripped 1]
  - [Method] System.Boolean VerifySignature(System.Security.Cryptography.HashAlgorithm hash, System.Byte[] rgbSignature)

class System.Security.Cryptography.AsymmetricSignatureFormatter  [mscorlib.dll | kept 1/5, stripped 4]
  - [Method] System.Byte[] CreateSignature(System.Byte[] rgbHash)
  - [Method] System.Byte[] CreateSignature(System.Security.Cryptography.HashAlgorithm hash)
  - [Method] System.Void SetHashAlgorithm(System.String strName)
  - [Method] System.Void SetKey(System.Security.Cryptography.AsymmetricAlgorithm key)

class System.Security.Cryptography.CryptoConfig  [mscorlib.dll | kept 5/8, stripped 3]
  - [Ctor] .ctor()
  - [Method] static System.Void AddAlgorithm(System.Type algorithm, System.String[] names)
  - [Method] static System.Void AddOID(System.String oid, System.String[] names)

class System.Security.Cryptography.CryptographicUnexpectedOperationException  [mscorlib.dll | kept 3/5, stripped 2]
  - [Ctor] .ctor(System.String message, System.Exception inner)
  - [Ctor] .ctor(System.String format, System.String insert)

class System.Security.Cryptography.CspParameters  [mscorlib.dll | kept 9/14, stripped 5]
  - [Ctor] .ctor(System.Int32 dwTypeIn, System.String strProviderNameIn)
  - [PropertyAccessor] System.Security.SecureString get_KeyPassword()
  - [PropertyAccessor] System.Void set_KeyPassword(System.Security.SecureString value)
  - [PropertyAccessor] System.IntPtr get_ParentWindowHandle()
  - [PropertyAccessor] System.Void set_ParentWindowHandle(System.IntPtr value)

class System.Security.Cryptography.DES  [mscorlib.dll | kept 6/7, stripped 1]
  - [Method] static System.Security.Cryptography.DES Create(System.String algName)

class System.Security.Cryptography.DSA  [mscorlib.dll | kept 7/9, stripped 2]
  - [Method] static System.Security.Cryptography.DSA Create(System.String algName)
  - [Method] System.Byte[] CreateSignature(System.Byte[] rgbHash)

class System.Security.Cryptography.DSACryptoServiceProvider  [mscorlib.dll | kept 8/26, stripped 18]
  - [Ctor] .ctor(System.Int32 dwKeySize, System.Security.Cryptography.CspParameters parameters)
  - [Ctor] .ctor(System.Security.Cryptography.CspParameters parameters)
  - [PropertyAccessor] System.Security.Cryptography.CspKeyContainerInfo get_CspKeyContainerInfo()
  - [PropertyAccessor] System.String get_KeyExchangeAlgorithm()
  - [PropertyAccessor] System.Boolean get_PersistKeyInCsp()
  - [PropertyAccessor] System.Void set_PersistKeyInCsp(System.Boolean value)
  - [PropertyAccessor] System.String get_SignatureAlgorithm()
  - [PropertyAccessor] static System.Boolean get_UseMachineKeyStore()
  - [PropertyAccessor] static System.Void set_UseMachineKeyStore(System.Boolean value)
  - [Method] System.Byte[] CreateSignature(System.Byte[] rgbHash)
  - [Method] System.Byte[] ExportCspBlob(System.Boolean includePrivateParameters)
  - [Method] System.Void ImportCspBlob(System.Byte[] keyBlob)
  - [Method] System.Byte[] SignData(System.Byte[] buffer)
  - [Method] System.Byte[] SignData(System.Byte[] buffer, System.Int32 offset, System.Int32 count)
  - [Method] System.Byte[] SignData(System.IO.Stream inputStream)
  - [Method] System.Byte[] SignHash(System.Byte[] rgbHash, System.String str)
  - [Method] System.Boolean VerifyData(System.Byte[] rgbData, System.Byte[] rgbSignature)
  - [Method] System.Boolean VerifyHash(System.Byte[] rgbHash, System.String str, System.Byte[] rgbSignature)

class System.Security.Cryptography.DSASignatureFormatter  [mscorlib.dll | kept 1/5, stripped 4]
  - [Ctor] .ctor(System.Security.Cryptography.AsymmetricAlgorithm key)
  - [Method] System.Byte[] CreateSignature(System.Byte[] rgbHash)
  - [Method] System.Void SetHashAlgorithm(System.String strName)
  - [Method] System.Void SetKey(System.Security.Cryptography.AsymmetricAlgorithm key)

class System.Security.Cryptography.DeriveBytes  [mscorlib.dll | kept 4/5, stripped 1]
  - [Method] System.Void Reset()

class System.Security.Cryptography.HMAC  [mscorlib.dll | kept 10/13, stripped 3]
  - [PropertyAccessor] System.String get_HashName()
  - [PropertyAccessor] System.Void set_HashName(System.String value)
  - [Method] static System.Security.Cryptography.HMAC Create(System.String algorithmName)

class System.Security.Cryptography.HMACSHA384  [mscorlib.dll | kept 2/4, stripped 2]
  - [PropertyAccessor] System.Boolean get_ProduceLegacyHmacValues()
  - [PropertyAccessor] System.Void set_ProduceLegacyHmacValues(System.Boolean value)

class System.Security.Cryptography.HMACSHA512  [mscorlib.dll | kept 2/4, stripped 2]
  - [PropertyAccessor] System.Boolean get_ProduceLegacyHmacValues()
  - [PropertyAccessor] System.Void set_ProduceLegacyHmacValues(System.Boolean value)

struct System.Security.Cryptography.HashAlgorithmName  [mscorlib.dll | kept 11/13, stripped 2]
  - [PropertyAccessor] static System.Security.Cryptography.HashAlgorithmName get_MD5()
  - [Method] static System.Boolean op_Inequality(System.Security.Cryptography.HashAlgorithmName left, System.Security.Cryptography.HashAlgorithmName right)

interface System.Security.Cryptography.ICryptoTransform  [mscorlib.dll | kept 5/6, stripped 1]
  - [PropertyAccessor] System.Boolean get_CanReuseTransform()

class System.Security.Cryptography.KeyedHashAlgorithm  [mscorlib.dll | kept 5/7, stripped 2]
  - [Method] static System.Security.Cryptography.KeyedHashAlgorithm Create()
  - [Method] static System.Security.Cryptography.KeyedHashAlgorithm Create(System.String algName)

class System.Security.Cryptography.Oid  [System.dll | kept 8/10, stripped 2]
  - [PropertyAccessor] System.Void set_FriendlyName(System.String value)
  - [Method] static System.Security.Cryptography.Oid FromFriendlyName(System.String friendlyName, System.Security.Cryptography.OidGroup group)

class System.Security.Cryptography.OidCollection  [System.dll | kept 7/9, stripped 2]
  - [PropertyAccessor] System.Security.Cryptography.Oid get_Item(System.String oid)
  - [Method] System.Void CopyTo(System.Security.Cryptography.Oid[] array, System.Int32 index)

class System.Security.Cryptography.RC2  [mscorlib.dll | kept 5/8, stripped 3]
  - [PropertyAccessor] System.Void set_EffectiveKeySize(System.Int32 value)
  - [Method] static System.Security.Cryptography.RC2 Create()
  - [Method] static System.Security.Cryptography.RC2 Create(System.String AlgName)

class System.Security.Cryptography.RC2CryptoServiceProvider  [mscorlib.dll | kept 6/9, stripped 3]
  - [PropertyAccessor] System.Void set_EffectiveKeySize(System.Int32 value)
  - [PropertyAccessor] System.Boolean get_UseSalt()
  - [PropertyAccessor] System.Void set_UseSalt(System.Boolean value)

class System.Security.Cryptography.RNGCryptoServiceProvider  [mscorlib.dll | kept 3/7, stripped 4]
  - [Ctor] .ctor(System.Byte[] rgb)
  - [Ctor] .ctor(System.Security.Cryptography.CspParameters cspParams)
  - [Ctor] .ctor(System.String str)
  - [Method] System.Void GetNonZeroBytes(System.Byte[] data)

class System.Security.Cryptography.RSA  [mscorlib.dll | kept 7/23, stripped 16]
  - [PropertyAccessor] System.String get_KeyExchangeAlgorithm()
  - [PropertyAccessor] System.String get_SignatureAlgorithm()
  - [Method] static System.Security.Cryptography.RSA Create(System.String algName)
  - [Method] System.Byte[] Decrypt(System.Byte[] data, System.Security.Cryptography.RSAEncryptionPadding padding)
  - [Method] System.Byte[] DecryptValue(System.Byte[] rgb)
  - [Method] System.Byte[] Encrypt(System.Byte[] data, System.Security.Cryptography.RSAEncryptionPadding padding)
  - [Method] System.Byte[] HashData(System.Byte[] data, System.Int32 offset, System.Int32 count, System.Security.Cryptography.HashAlgorithmName hashAlgorithm)
  - [Method] System.Byte[] HashData(System.IO.Stream data, System.Security.Cryptography.HashAlgorithmName hashAlgorithm)
  - [Method] System.Byte[] SignData(System.Byte[] data, System.Int32 offset, System.Int32 count, System.Security.Cryptography.HashAlgorithmName hashAlgorithm, System.Security.Cryptography.RSASignaturePadding padding)
  - [Method] System.Byte[] SignData(System.Byte[] data, System.Security.Cryptography.HashAlgorithmName hashAlgorithm, System.Security.Cryptography.RSASignaturePadding padding)
  - [Method] System.Byte[] SignData(System.IO.Stream data, System.Security.Cryptography.HashAlgorithmName hashAlgorithm, System.Security.Cryptography.RSASignaturePadding padding)
  - [Method] System.Byte[] SignHash(System.Byte[] hash, System.Security.Cryptography.HashAlgorithmName hashAlgorithm, System.Security.Cryptography.RSASignaturePadding padding)
  - [Method] System.Boolean VerifyData(System.Byte[] data, System.Byte[] signature, System.Security.Cryptography.HashAlgorithmName hashAlgorithm, System.Security.Cryptography.RSASignaturePadding padding)
  - [Method] System.Boolean VerifyData(System.Byte[] data, System.Int32 offset, System.Int32 count, System.Byte[] signature, System.Security.Cryptography.HashAlgorithmName hashAlgorithm, System.Security.Cryptography.RSASignaturePadding padding)
  - [Method] System.Boolean VerifyData(System.IO.Stream data, System.Byte[] signature, System.Security.Cryptography.HashAlgorithmName hashAlgorithm, System.Security.Cryptography.RSASignaturePadding padding)
  - [Method] System.Boolean VerifyHash(System.Byte[] hash, System.Byte[] signature, System.Security.Cryptography.HashAlgorithmName hashAlgorithm, System.Security.Cryptography.RSASignaturePadding padding)

class System.Security.Cryptography.RSACryptoServiceProvider  [mscorlib.dll | kept 12/34, stripped 22]
  - [PropertyAccessor] System.Security.Cryptography.CspKeyContainerInfo get_CspKeyContainerInfo()
  - [PropertyAccessor] System.String get_KeyExchangeAlgorithm()
  - [PropertyAccessor] System.Boolean get_PersistKeyInCsp()
  - [PropertyAccessor] System.Void set_PersistKeyInCsp(System.Boolean value)
  - [PropertyAccessor] System.String get_SignatureAlgorithm()
  - [PropertyAccessor] static System.Void set_UseMachineKeyStore(System.Boolean value)
  - [Method] System.Byte[] Decrypt(System.Byte[] rgb, System.Boolean fOAEP)
  - [Method] System.Byte[] Decrypt(System.Byte[] data, System.Security.Cryptography.RSAEncryptionPadding padding)
  - [Method] System.Byte[] DecryptValue(System.Byte[] rgb)
  - [Method] System.Byte[] Encrypt(System.Byte[] rgb, System.Boolean fOAEP)
  - [Method] System.Byte[] Encrypt(System.Byte[] data, System.Security.Cryptography.RSAEncryptionPadding padding)
  - [Method] System.Byte[] ExportCspBlob(System.Boolean includePrivateParameters)
  - [Method] System.Byte[] HashData(System.Byte[] data, System.Int32 offset, System.Int32 count, System.Security.Cryptography.HashAlgorithmName hashAlgorithm)
  - [Method] System.Byte[] HashData(System.IO.Stream data, System.Security.Cryptography.HashAlgorithmName hashAlgorithm)
  - [Method] System.Void ImportCspBlob(System.Byte[] keyBlob)
  - [Method] System.Byte[] SignData(System.Byte[] buffer, System.Int32 offset, System.Int32 count, System.Object halg)
  - [Method] System.Byte[] SignData(System.Byte[] buffer, System.Object halg)
  - [Method] System.Byte[] SignData(System.IO.Stream inputStream, System.Object halg)
  - [Method] System.Byte[] SignHash(System.Byte[] hash, System.Security.Cryptography.HashAlgorithmName hashAlgorithm, System.Security.Cryptography.RSASignaturePadding padding)
  - [Method] System.Byte[] SignHash(System.Byte[] rgbHash, System.String str)
  - [Method] System.Boolean VerifyData(System.Byte[] buffer, System.Object halg, System.Byte[] signature)
  - [Method] System.Boolean VerifyHash(System.Byte[] hash, System.Byte[] signature, System.Security.Cryptography.HashAlgorithmName hashAlgorithm, System.Security.Cryptography.RSASignaturePadding padding)

class System.Security.Cryptography.RSAPKCS1SignatureFormatter  [mscorlib.dll | kept 1/5, stripped 4]
  - [Ctor] .ctor(System.Security.Cryptography.AsymmetricAlgorithm key)
  - [Method] System.Byte[] CreateSignature(System.Byte[] rgbHash)
  - [Method] System.Void SetHashAlgorithm(System.String strName)
  - [Method] System.Void SetKey(System.Security.Cryptography.AsymmetricAlgorithm key)

class System.Security.Cryptography.RandomNumberGenerator  [mscorlib.dll | kept 6/8, stripped 2]
  - [Method] static System.Security.Cryptography.RandomNumberGenerator Create(System.String rngName)
  - [Method] System.Void GetNonZeroBytes(System.Byte[] data)

class System.Security.Cryptography.Rfc2898DeriveBytes  [mscorlib.dll | kept 3/13, stripped 10]
  - [Ctor] .ctor(System.Byte[] password, System.Byte[] salt, System.Int32 iterations)
  - [Ctor] .ctor(System.String password, System.Byte[] salt)
  - [Ctor] .ctor(System.String password, System.Int32 saltSize)
  - [Ctor] .ctor(System.String password, System.Int32 saltSize, System.Int32 iterations)
  - [PropertyAccessor] System.Int32 get_IterationCount()
  - [PropertyAccessor] System.Void set_IterationCount(System.Int32 value)
  - [PropertyAccessor] System.Byte[] get_Salt()
  - [PropertyAccessor] System.Void set_Salt(System.Byte[] value)
  - [Method] System.Byte[] CryptDeriveKey(System.String algname, System.String alghashname, System.Int32 keySize, System.Byte[] rgbIV)
  - [Method] System.Void Reset()

class System.Security.Cryptography.Rijndael  [mscorlib.dll | kept 1/3, stripped 2]
  - [Method] static System.Security.Cryptography.Rijndael Create()
  - [Method] static System.Security.Cryptography.Rijndael Create(System.String algName)

class System.Security.Cryptography.SHA1  [mscorlib.dll | kept 2/3, stripped 1]
  - [Method] static System.Security.Cryptography.SHA1 Create(System.String hashName)

class System.Security.Cryptography.SHA256  [mscorlib.dll | kept 2/3, stripped 1]
  - [Method] static System.Security.Cryptography.SHA256 Create(System.String hashName)

class System.Security.Cryptography.SHA384  [mscorlib.dll | kept 2/3, stripped 1]
  - [Method] static System.Security.Cryptography.SHA384 Create(System.String hashName)

class System.Security.Cryptography.SHA512  [mscorlib.dll | kept 2/3, stripped 1]
  - [Method] static System.Security.Cryptography.SHA512 Create(System.String hashName)

class System.Security.Cryptography.SignatureDescription  [mscorlib.dll | kept 5/13, stripped 8]
  - [Ctor] .ctor(System.Security.SecurityElement el)
  - [PropertyAccessor] System.String get_DeformatterAlgorithm()
  - [PropertyAccessor] System.String get_DigestAlgorithm()
  - [PropertyAccessor] System.String get_FormatterAlgorithm()
  - [PropertyAccessor] System.String get_KeyAlgorithm()
  - [Method] System.Security.Cryptography.AsymmetricSignatureDeformatter CreateDeformatter(System.Security.Cryptography.AsymmetricAlgorithm key)
  - [Method] System.Security.Cryptography.HashAlgorithm CreateDigest()
  - [Method] System.Security.Cryptography.AsymmetricSignatureFormatter CreateFormatter(System.Security.Cryptography.AsymmetricAlgorithm key)

class System.Security.Cryptography.SymmetricAlgorithm  [mscorlib.dll | kept 35/38, stripped 3]
  - [PropertyAccessor] System.Void set_FeedbackSize(System.Int32 value)
  - [PropertyAccessor] System.Security.Cryptography.KeySizes[] get_LegalBlockSizes()
  - [Method] static System.Security.Cryptography.SymmetricAlgorithm Create()

class System.Security.Cryptography.TripleDES  [mscorlib.dll | kept 5/6, stripped 1]
  - [Method] static System.Security.Cryptography.TripleDES Create(System.String str)

```

### `System.Security.Cryptography.X509Certificates`（17 个类型）

```text
class System.Security.Cryptography.X509Certificates.RSACertificateExtensions  [System.Core.dll | kept 1/2, stripped 1]
  - [Method] static System.Security.Cryptography.RSA GetRSAPrivateKey(System.Security.Cryptography.X509Certificates.X509Certificate2 certificate)

class System.Security.Cryptography.X509Certificates.X500DistinguishedName  [System.dll | kept 6/8, stripped 2]
  - [Ctor] .ctor(System.Security.Cryptography.AsnEncodedData encodedDistinguishedName)
  - [Ctor] .ctor(System.Security.Cryptography.X509Certificates.X500DistinguishedName distinguishedName)

class System.Security.Cryptography.X509Certificates.X509Certificate  [mscorlib.dll | kept 26/53, stripped 27]
  - [Ctor] .ctor(System.Byte[] rawData, System.Security.SecureString password)
  - [Ctor] .ctor(System.Byte[] rawData, System.Security.SecureString password, System.Security.Cryptography.X509Certificates.X509KeyStorageFlags keyStorageFlags)
  - [Ctor] .ctor(System.IntPtr handle)
  - [Ctor] .ctor(System.String fileName)
  - [Ctor] .ctor(System.String fileName, System.Security.SecureString password)
  - [Ctor] .ctor(System.String fileName, System.Security.SecureString password, System.Security.Cryptography.X509Certificates.X509KeyStorageFlags keyStorageFlags)
  - [Ctor] .ctor(System.String fileName, System.String password)
  - [Ctor] .ctor(System.String fileName, System.String password, System.Security.Cryptography.X509Certificates.X509KeyStorageFlags keyStorageFlags)
  - [PropertyAccessor] System.IntPtr get_Handle()
  - [Method] static System.Security.Cryptography.X509Certificates.X509Certificate CreateFromCertFile(System.String filename)
  - [Method] static System.Security.Cryptography.X509Certificates.X509Certificate CreateFromSignedFile(System.String filename)
  - [Method] System.Byte[] Export(System.Security.Cryptography.X509Certificates.X509ContentType contentType)
  - [Method] System.Byte[] Export(System.Security.Cryptography.X509Certificates.X509ContentType contentType, System.Security.SecureString password)
  - [Method] System.String GetEffectiveDateString()
  - [Method] System.String GetExpirationDateString()
  - [Method] System.String GetFormat()
  - [Method] System.String GetIssuerName()
  - [Method] System.String GetKeyAlgorithmParametersString()
  - [Method] System.String GetName()
  - [Method] System.String GetPublicKeyString()
  - [Method] System.String GetRawCertDataString()
  - [Method] System.Void Import(System.Byte[] rawData)
  - [Method] System.Void Import(System.Byte[] rawData, System.Security.SecureString password, System.Security.Cryptography.X509Certificates.X509KeyStorageFlags keyStorageFlags)
  - [Method] System.Void Import(System.Byte[] rawData, System.String password, System.Security.Cryptography.X509Certificates.X509KeyStorageFlags keyStorageFlags)
  - [Method] System.Void Import(System.String fileName)
  - [Method] System.Void Import(System.String fileName, System.Security.SecureString password, System.Security.Cryptography.X509Certificates.X509KeyStorageFlags keyStorageFlags)
  - [Method] System.Void Import(System.String fileName, System.String password, System.Security.Cryptography.X509Certificates.X509KeyStorageFlags keyStorageFlags)

class System.Security.Cryptography.X509Certificates.X509Certificate2  [System.dll | kept 24/45, stripped 21]
  - [Ctor] .ctor(System.Byte[] rawData, System.Security.SecureString password)
  - [Ctor] .ctor(System.Byte[] rawData, System.Security.SecureString password, System.Security.Cryptography.X509Certificates.X509KeyStorageFlags keyStorageFlags)
  - [Ctor] .ctor(System.Byte[] rawData, System.String password, System.Security.Cryptography.X509Certificates.X509KeyStorageFlags keyStorageFlags)
  - [Ctor] .ctor(System.IntPtr handle)
  - [Ctor] .ctor(System.String fileName)
  - [Ctor] .ctor(System.String fileName, System.Security.SecureString password)
  - [Ctor] .ctor(System.String fileName, System.Security.SecureString password, System.Security.Cryptography.X509Certificates.X509KeyStorageFlags keyStorageFlags)
  - [Ctor] .ctor(System.String fileName, System.String password)
  - [Ctor] .ctor(System.String fileName, System.String password, System.Security.Cryptography.X509Certificates.X509KeyStorageFlags keyStorageFlags)
  - [PropertyAccessor] System.Boolean get_Archived()
  - [PropertyAccessor] System.Void set_Archived(System.Boolean value)
  - [PropertyAccessor] System.String get_FriendlyName()
  - [PropertyAccessor] System.Void set_FriendlyName(System.String value)
  - [PropertyAccessor] System.Void set_PrivateKey(System.Security.Cryptography.AsymmetricAlgorithm value)
  - [Method] static System.Security.Cryptography.X509Certificates.X509ContentType GetCertContentType(System.String fileName)
  - [Method] System.Void Import(System.Byte[] rawData)
  - [Method] System.Void Import(System.Byte[] rawData, System.Security.SecureString password, System.Security.Cryptography.X509Certificates.X509KeyStorageFlags keyStorageFlags)
  - [Method] System.Void Import(System.Byte[] rawData, System.String password, System.Security.Cryptography.X509Certificates.X509KeyStorageFlags keyStorageFlags)
  - [Method] System.Void Import(System.String fileName)
  - [Method] System.Void Import(System.String fileName, System.Security.SecureString password, System.Security.Cryptography.X509Certificates.X509KeyStorageFlags keyStorageFlags)
  - [Method] System.Void Import(System.String fileName, System.String password, System.Security.Cryptography.X509Certificates.X509KeyStorageFlags keyStorageFlags)

class System.Security.Cryptography.X509Certificates.X509Certificate2Collection  [System.dll | kept 8/22, stripped 14]
  - [Ctor] .ctor(System.Security.Cryptography.X509Certificates.X509Certificate2 certificate)
  - [Ctor] .ctor(System.Security.Cryptography.X509Certificates.X509Certificate2[] certificates)
  - [PropertyAccessor] System.Void set_Item(System.Int32 index, System.Security.Cryptography.X509Certificates.X509Certificate2 value)
  - [Method] System.Void AddRange(System.Security.Cryptography.X509Certificates.X509Certificate2[] certificates)
  - [Method] System.Byte[] Export(System.Security.Cryptography.X509Certificates.X509ContentType contentType)
  - [Method] System.Byte[] Export(System.Security.Cryptography.X509Certificates.X509ContentType contentType, System.String password)
  - [Method] System.Void Import(System.Byte[] rawData)
  - [Method] System.Void Import(System.Byte[] rawData, System.String password, System.Security.Cryptography.X509Certificates.X509KeyStorageFlags keyStorageFlags)
  - [Method] System.Void Import(System.String fileName)
  - [Method] System.Void Import(System.String fileName, System.String password, System.Security.Cryptography.X509Certificates.X509KeyStorageFlags keyStorageFlags)
  - [Method] System.Void Insert(System.Int32 index, System.Security.Cryptography.X509Certificates.X509Certificate2 certificate)
  - [Method] System.Void Remove(System.Security.Cryptography.X509Certificates.X509Certificate2 certificate)
  - [Method] System.Void RemoveRange(System.Security.Cryptography.X509Certificates.X509Certificate2[] certificates)
  - [Method] System.Void RemoveRange(System.Security.Cryptography.X509Certificates.X509Certificate2Collection certificates)

class System.Security.Cryptography.X509Certificates.X509Certificate2Enumerator  [System.dll | kept 2/3, stripped 1]
  - [Method] System.Void Reset()

class System.Security.Cryptography.X509Certificates.X509CertificateCollection  [System.dll | kept 7/15, stripped 8]
  - [Ctor] .ctor(System.Security.Cryptography.X509Certificates.X509Certificate[] value)
  - [PropertyAccessor] System.Void set_Item(System.Int32 index, System.Security.Cryptography.X509Certificates.X509Certificate value)
  - [Method] System.Void AddRange(System.Security.Cryptography.X509Certificates.X509Certificate[] value)
  - [Method] System.Boolean Contains(System.Security.Cryptography.X509Certificates.X509Certificate value)
  - [Method] System.Void CopyTo(System.Security.Cryptography.X509Certificates.X509Certificate[] array, System.Int32 index)
  - [Method] System.Int32 IndexOf(System.Security.Cryptography.X509Certificates.X509Certificate value)
  - [Method] System.Void Insert(System.Int32 index, System.Security.Cryptography.X509Certificates.X509Certificate value)
  - [Method] System.Void Remove(System.Security.Cryptography.X509Certificates.X509Certificate value)

class System.Security.Cryptography.X509Certificates.X509CertificateCollection+X509CertificateEnumerator  [System.dll | kept 3/4, stripped 1]
  - [Method] System.Void Reset()

class System.Security.Cryptography.X509Certificates.X509Chain  [System.dll | kept 10/14, stripped 4]
  - [PropertyAccessor] System.IntPtr get_ChainContext()
  - [PropertyAccessor] System.Void set_ChainPolicy(System.Security.Cryptography.X509Certificates.X509ChainPolicy value)
  - [PropertyAccessor] System.Security.Cryptography.X509Certificates.X509ChainStatus[] get_ChainStatus()
  - [PropertyAccessor] Microsoft.Win32.SafeHandles.SafeX509ChainHandle get_SafeHandle()

class System.Security.Cryptography.X509Certificates.X509ChainElement  [System.dll | kept 2/3, stripped 1]
  - [PropertyAccessor] System.String get_Information()

class System.Security.Cryptography.X509Certificates.X509ChainElementCollection  [System.dll | kept 5/6, stripped 1]
  - [Method] System.Void CopyTo(System.Security.Cryptography.X509Certificates.X509ChainElement[] array, System.Int32 index)

class System.Security.Cryptography.X509Certificates.X509ChainPolicy  [System.dll | kept 9/15, stripped 6]
  - [PropertyAccessor] System.Security.Cryptography.OidCollection get_ApplicationPolicy()
  - [PropertyAccessor] System.Security.Cryptography.OidCollection get_CertificatePolicy()
  - [PropertyAccessor] System.Void set_RevocationFlag(System.Security.Cryptography.X509Certificates.X509RevocationFlag value)
  - [PropertyAccessor] System.TimeSpan get_UrlRetrievalTimeout()
  - [PropertyAccessor] System.Void set_UrlRetrievalTimeout(System.TimeSpan value)
  - [PropertyAccessor] System.Void set_VerificationTime(System.DateTime value)

struct System.Security.Cryptography.X509Certificates.X509ChainStatus  [System.dll | kept 3/4, stripped 1]
  - [PropertyAccessor] System.String get_StatusInformation()

class System.Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension  [System.dll | kept 4/5, stripped 1]
  - [PropertyAccessor] System.Security.Cryptography.OidCollection get_EnhancedKeyUsages()

class System.Security.Cryptography.X509Certificates.X509Extension  [System.dll | kept 5/7, stripped 2]
  - [Ctor] .ctor(System.Security.Cryptography.AsnEncodedData encodedExtension, System.Boolean critical)
  - [Ctor] .ctor(System.Security.Cryptography.Oid oid, System.Byte[] rawData, System.Boolean critical)

class System.Security.Cryptography.X509Certificates.X509ExtensionCollection  [System.dll | kept 7/9, stripped 2]
  - [PropertyAccessor] System.Security.Cryptography.X509Certificates.X509Extension get_Item(System.Int32 index)
  - [Method] System.Void CopyTo(System.Security.Cryptography.X509Certificates.X509Extension[] array, System.Int32 index)

class System.Security.Cryptography.X509Certificates.X509Store  [System.dll | kept 5/18, stripped 13]
  - [Ctor] .ctor()
  - [Ctor] .ctor(System.IntPtr storeHandle)
  - [Ctor] .ctor(System.Security.Cryptography.X509Certificates.StoreLocation storeLocation)
  - [Ctor] .ctor(System.Security.Cryptography.X509Certificates.StoreName storeName)
  - [Ctor] .ctor(System.String storeName)
  - [Ctor] .ctor(System.String storeName, System.Security.Cryptography.X509Certificates.StoreLocation storeLocation)
  - [PropertyAccessor] System.Security.Cryptography.X509Certificates.StoreLocation get_Location()
  - [PropertyAccessor] System.String get_Name()
  - [PropertyAccessor] System.IntPtr get_StoreHandle()
  - [Method] System.Void Add(System.Security.Cryptography.X509Certificates.X509Certificate2 certificate)
  - [Method] System.Void AddRange(System.Security.Cryptography.X509Certificates.X509Certificate2Collection certificates)
  - [Method] System.Void Remove(System.Security.Cryptography.X509Certificates.X509Certificate2 certificate)
  - [Method] System.Void RemoveRange(System.Security.Cryptography.X509Certificates.X509Certificate2Collection certificates)

```

### `System.Security.Permissions`（1 个类型）

```text
class System.Security.Permissions.SecurityAttribute  [mscorlib.dll | kept 3/6, stripped 3]
  - [PropertyAccessor] System.Security.Permissions.SecurityAction get_Action()
  - [PropertyAccessor] System.Boolean get_Unrestricted()
  - [PropertyAccessor] System.Void set_Unrestricted(System.Boolean value)

```

### `System.Security.Principal`（4 个类型）

```text
class System.Security.Principal.GenericIdentity  [mscorlib.dll | kept 6/8, stripped 2]
  - [Ctor] .ctor(System.String name)
  - [PropertyAccessor] System.Boolean get_IsAuthenticated()

class System.Security.Principal.GenericPrincipal  [mscorlib.dll | kept 2/3, stripped 1]
  - [Method] System.Boolean IsInRole(System.String role)

interface System.Security.Principal.IIdentity  [mscorlib.dll | kept 2/3, stripped 1]
  - [PropertyAccessor] System.Boolean get_IsAuthenticated()

interface System.Security.Principal.IPrincipal  [mscorlib.dll | kept 0/2, stripped 2]
  - [PropertyAccessor] System.Security.Principal.IIdentity get_Identity()
  - [Method] System.Boolean IsInRole(System.String role)

```

### `System.Text`（10 个类型）

```text
class System.Text.Decoder  [mscorlib.dll | kept 12/13, stripped 1]
  - [PropertyAccessor] System.Void set_Fallback(System.Text.DecoderFallback value)

class System.Text.DecoderExceptionFallbackBuffer  [mscorlib.dll | kept 4/5, stripped 1]
  - [Method] System.Boolean MovePrevious()

class System.Text.DecoderFallbackBuffer  [mscorlib.dll | kept 5/6, stripped 1]
  - [Method] System.Boolean MovePrevious()

class System.Text.DecoderFallbackException  [mscorlib.dll | kept 2/6, stripped 4]
  - [Ctor] .ctor(System.String message)
  - [Ctor] .ctor(System.String message, System.Exception innerException)
  - [PropertyAccessor] System.Byte[] get_BytesUnknown()
  - [PropertyAccessor] System.Int32 get_Index()

class System.Text.DecoderReplacementFallbackBuffer  [mscorlib.dll | kept 5/6, stripped 1]
  - [Method] System.Boolean MovePrevious()

class System.Text.Encoder  [mscorlib.dll | kept 10/11, stripped 1]
  - [PropertyAccessor] System.Void set_Fallback(System.Text.EncoderFallback value)

class System.Text.EncoderFallbackException  [mscorlib.dll | kept 1/8, stripped 7]
  - [Ctor] .ctor(System.String message)
  - [Ctor] .ctor(System.String message, System.Exception innerException)
  - [PropertyAccessor] System.Char get_CharUnknown()
  - [PropertyAccessor] System.Char get_CharUnknownHigh()
  - [PropertyAccessor] System.Char get_CharUnknownLow()
  - [PropertyAccessor] System.Int32 get_Index()
  - [Method] System.Boolean IsUnknownSurrogate()

class System.Text.EncodingInfo  [mscorlib.dll | kept 3/6, stripped 3]
  - [PropertyAccessor] System.String get_DisplayName()
  - [PropertyAccessor] System.String get_Name()
  - [Method] System.Text.Encoding GetEncoding()

class System.Text.EncodingProvider  [mscorlib.dll | kept 4/5, stripped 1]
  - [Ctor] .ctor()

class System.Text.UnicodeEncoding  [mscorlib.dll | kept 21/22, stripped 1]
  - [ConstField] const System.Int32 CharSize

```

### `System.Text.RegularExpressions`（2 个类型）

```text
class System.Text.RegularExpressions.RegexMatchTimeoutException  [System.dll | kept 6/8, stripped 2]
  - [Ctor] .ctor(System.String message)
  - [Ctor] .ctor(System.String message, System.Exception inner)

class System.Text.RegularExpressions.RegexRunner  [System.dll | kept 35/38, stripped 3]
  - [Method] static System.Boolean CharInClass(System.Char ch, System.String charClass)
  - [Method] static System.Boolean CharInSet(System.Char ch, System.String set, System.String category)
  - [Method] System.Text.RegularExpressions.Match Scan(System.Text.RegularExpressions.Regex regex, System.String text, System.Int32 textbeg, System.Int32 textend, System.Int32 textstart, System.Int32 prevlen, System.Boolean quick)

```

### `System.Threading`（31 个类型）

```text
class System.Threading.AbandonedMutexException  [mscorlib.dll | kept 3/9, stripped 6]
  - [Ctor] .ctor(System.String message)
  - [Ctor] .ctor(System.String message, System.Exception inner)
  - [Ctor] .ctor(System.String message, System.Exception inner, System.Int32 location, System.Threading.WaitHandle handle)
  - [Ctor] .ctor(System.String message, System.Int32 location, System.Threading.WaitHandle handle)
  - [PropertyAccessor] System.Threading.Mutex get_Mutex()
  - [PropertyAccessor] System.Int32 get_MutexIndex()

struct System.Threading.AsyncFlowControl  [mscorlib.dll | kept 5/7, stripped 2]
  - [Method] static System.Boolean op_Equality(System.Threading.AsyncFlowControl a, System.Threading.AsyncFlowControl b)
  - [Method] static System.Boolean op_Inequality(System.Threading.AsyncFlowControl a, System.Threading.AsyncFlowControl b)

struct System.Threading.AsyncLocalValueChangedArgs`1  [mscorlib.dll | kept 1/3, stripped 2]
  - [PropertyAccessor] !0 get_PreviousValue()
  - [PropertyAccessor] System.Boolean get_ThreadContextChanged()

class System.Threading.AsyncLocal`1  [mscorlib.dll | kept 3/4, stripped 1]
  - [PropertyAccessor] !0 get_Value()

class System.Threading.CompressedStack  [mscorlib.dll | kept 1/5, stripped 4]
  - [Method] static System.Threading.CompressedStack Capture()
  - [Method] System.Threading.CompressedStack CreateCopy()
  - [Method] static System.Threading.CompressedStack GetCompressedStack()
  - [Method] static System.Void Run(System.Threading.CompressedStack compressedStack, System.Threading.ContextCallback callback, System.Object state)

delegate System.Threading.ContextCallback  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object state, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.Threading.EventWaitHandle  [mscorlib.dll | kept 4/7, stripped 3]
  - [Ctor] .ctor(System.Boolean initialState, System.Threading.EventResetMode mode, System.String name, System.Boolean& createdNew)
  - [Method] static System.Threading.EventWaitHandle OpenExisting(System.String name)
  - [Method] static System.Boolean TryOpenExisting(System.String name, System.Threading.EventWaitHandle& result)

class System.Threading.LazyInitializer  [mscorlib.dll | kept 3/4, stripped 1]
  - [Method] static !!0 EnsureInitialized<T>(!!0& target, System.Boolean& initialized, System.Object& syncLock)

class System.Threading.LockRecursionException  [mscorlib.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.Threading.ManualResetEventSlim  [mscorlib.dll | kept 12/16, stripped 4]
  - [Method] System.Void Wait()
  - [Method] System.Void Wait(System.Threading.CancellationToken cancellationToken)
  - [Method] System.Boolean Wait(System.TimeSpan timeout)
  - [Method] System.Boolean Wait(System.TimeSpan timeout, System.Threading.CancellationToken cancellationToken)

class System.Threading.Mutex  [mscorlib.dll | kept 0/7, stripped 7]
  - [Ctor] .ctor()
  - [Ctor] .ctor(System.Boolean initiallyOwned)
  - [Ctor] .ctor(System.Boolean initiallyOwned, System.String name)
  - [Ctor] .ctor(System.Boolean initiallyOwned, System.String name, System.Boolean& createdNew)
  - [Method] static System.Threading.Mutex OpenExisting(System.String name)
  - [Method] System.Void ReleaseMutex()
  - [Method] static System.Boolean TryOpenExisting(System.String name, System.Threading.Mutex& result)

delegate System.Threading.ParameterizedThreadStart  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object obj, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.Threading.ReaderWriterLock  [mscorlib.dll | kept 7/16, stripped 9]
  - [PropertyAccessor] System.Int32 get_WriterSeqNum()
  - [Method] System.Void AcquireReaderLock(System.TimeSpan timeout)
  - [Method] System.Void AcquireWriterLock(System.TimeSpan timeout)
  - [Method] System.Boolean AnyWritersSince(System.Int32 seqNum)
  - [Method] System.Void DowngradeFromWriterLock(System.Threading.LockCookie& lockCookie)
  - [Method] System.Threading.LockCookie ReleaseLock()
  - [Method] System.Void RestoreLock(System.Threading.LockCookie& lockCookie)
  - [Method] System.Threading.LockCookie UpgradeToWriterLock(System.Int32 millisecondsTimeout)
  - [Method] System.Threading.LockCookie UpgradeToWriterLock(System.TimeSpan timeout)

class System.Threading.ReaderWriterLockSlim  [System.Core.dll | kept 18/26, stripped 8]
  - [PropertyAccessor] System.Int32 get_CurrentReadCount()
  - [PropertyAccessor] System.Threading.LockRecursionPolicy get_RecursionPolicy()
  - [Method] System.Void EnterReadLock()
  - [Method] System.Void ExitReadLock()
  - [Method] System.Boolean TryEnterReadLock(System.Int32 millisecondsTimeout)
  - [Method] System.Boolean TryEnterReadLock(System.TimeSpan timeout)
  - [Method] System.Boolean TryEnterUpgradeableReadLock(System.TimeSpan timeout)
  - [Method] System.Boolean TryEnterWriteLock(System.TimeSpan timeout)

class System.Threading.SemaphoreFullException  [mscorlib.dll | kept 2/4, stripped 2]
  - [Ctor] .ctor(System.String message)
  - [Ctor] .ctor(System.String message, System.Exception innerException)

delegate System.Threading.SendOrPostCallback  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object state, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

struct System.Threading.SpinLock  [mscorlib.dll | kept 6/10, stripped 4]
  - [PropertyAccessor] System.Boolean get_IsHeld()
  - [Method] System.Void Exit()
  - [Method] System.Void TryEnter(System.Boolean& lockTaken)
  - [Method] System.Void TryEnter(System.TimeSpan timeout, System.Boolean& lockTaken)

struct System.Threading.SpinWait  [mscorlib.dll | kept 3/7, stripped 4]
  - [Method] System.Void Reset()
  - [Method] static System.Void SpinUntil(System.Func`1<System.Boolean> condition)
  - [Method] static System.Boolean SpinUntil(System.Func`1<System.Boolean> condition, System.Int32 millisecondsTimeout)
  - [Method] static System.Boolean SpinUntil(System.Func`1<System.Boolean> condition, System.TimeSpan timeout)

class System.Threading.SynchronizationContext  [mscorlib.dll | kept 11/12, stripped 1]
  - [Method] System.Void SetWaitNotificationRequired()

class System.Threading.SynchronizationLockException  [mscorlib.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.Threading.ThreadAbortException  [mscorlib.dll | kept 0/1, stripped 1]
  - [PropertyAccessor] System.Object get_ExceptionState()

class System.Threading.ThreadInterruptedException  [mscorlib.dll | kept 2/4, stripped 2]
  - [Ctor] .ctor(System.String message)
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.Threading.ThreadPool  [mscorlib.dll | kept 5/19, stripped 14]
  - [Method] static System.Boolean BindHandle(System.IntPtr osHandle)
  - [Method] static System.Boolean BindHandle(System.Runtime.InteropServices.SafeHandle osHandle)
  - [Method] static System.Void GetAvailableThreads(System.Int32& workerThreads, System.Int32& completionPortThreads)
  - [Method] static System.Void GetMaxThreads(System.Int32& workerThreads, System.Int32& completionPortThreads)
  - [Method] static System.Void GetMinThreads(System.Int32& workerThreads, System.Int32& completionPortThreads)
  - [Method] static System.Threading.RegisteredWaitHandle RegisterWaitForSingleObject(System.Threading.WaitHandle waitObject, System.Threading.WaitOrTimerCallback callBack, System.Object state, System.Int64 millisecondsTimeOutInterval, System.Boolean executeOnlyOnce)
  - [Method] static System.Threading.RegisteredWaitHandle RegisterWaitForSingleObject(System.Threading.WaitHandle waitObject, System.Threading.WaitOrTimerCallback callBack, System.Object state, System.UInt32 millisecondsTimeOutInterval, System.Boolean executeOnlyOnce)
  - [Method] static System.Boolean SetMaxThreads(System.Int32 workerThreads, System.Int32 completionPortThreads)
  - [Method] static System.Boolean SetMinThreads(System.Int32 workerThreads, System.Int32 completionPortThreads)
  - [Method] static System.Boolean UnsafeQueueNativeOverlapped(System.Threading.NativeOverlapped* overlapped)
  - [Method] static System.Threading.RegisteredWaitHandle UnsafeRegisterWaitForSingleObject(System.Threading.WaitHandle waitObject, System.Threading.WaitOrTimerCallback callBack, System.Object state, System.Int32 millisecondsTimeOutInterval, System.Boolean executeOnlyOnce)
  - [Method] static System.Threading.RegisteredWaitHandle UnsafeRegisterWaitForSingleObject(System.Threading.WaitHandle waitObject, System.Threading.WaitOrTimerCallback callBack, System.Object state, System.Int64 millisecondsTimeOutInterval, System.Boolean executeOnlyOnce)
  - [Method] static System.Threading.RegisteredWaitHandle UnsafeRegisterWaitForSingleObject(System.Threading.WaitHandle waitObject, System.Threading.WaitOrTimerCallback callBack, System.Object state, System.TimeSpan timeout, System.Boolean executeOnlyOnce)
  - [Method] static System.Threading.RegisteredWaitHandle UnsafeRegisterWaitForSingleObject(System.Threading.WaitHandle waitObject, System.Threading.WaitOrTimerCallback callBack, System.Object state, System.UInt32 millisecondsTimeOutInterval, System.Boolean executeOnlyOnce)

class System.Threading.ThreadStateException  [mscorlib.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.Threading.Timeout  [mscorlib.dll | kept 1/2, stripped 1]
  - [ConstField] const System.Int32 Infinite

class System.Threading.Timer  [mscorlib.dll | kept 5/11, stripped 6]
  - [Ctor] .ctor(System.Threading.TimerCallback callback)
  - [Ctor] .ctor(System.Threading.TimerCallback callback, System.Object state, System.Int64 dueTime, System.Int64 period)
  - [Ctor] .ctor(System.Threading.TimerCallback callback, System.Object state, System.UInt32 dueTime, System.UInt32 period)
  - [Method] System.Boolean Change(System.Int64 dueTime, System.Int64 period)
  - [Method] System.Boolean Change(System.UInt32 dueTime, System.UInt32 period)
  - [Method] System.Boolean Dispose(System.Threading.WaitHandle notifyObject)

delegate System.Threading.TimerCallback  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object state, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.Threading.Volatile  [mscorlib.dll | kept 6/28, stripped 22]
  - [Method] static System.Byte Read(System.Byte& location)
  - [Method] static System.Double Read(System.Double& location)
  - [Method] static System.Int16 Read(System.Int16& location)
  - [Method] static System.Int64 Read(System.Int64& location)
  - [Method] static System.IntPtr Read(System.IntPtr& location)
  - [Method] static System.SByte Read(System.SByte& location)
  - [Method] static System.Single Read(System.Single& location)
  - [Method] static System.UInt16 Read(System.UInt16& location)
  - [Method] static System.UInt32 Read(System.UInt32& location)
  - [Method] static System.UInt64 Read(System.UInt64& location)
  - [Method] static System.UIntPtr Read(System.UIntPtr& location)
  - [Method] static System.Void Write(System.Byte& location, System.Byte value)
  - [Method] static System.Void Write(System.Double& location, System.Double value)
  - [Method] static System.Void Write(System.Int16& location, System.Int16 value)
  - [Method] static System.Void Write(System.Int64& location, System.Int64 value)
  - [Method] static System.Void Write(System.IntPtr& location, System.IntPtr value)
  - [Method] static System.Void Write(System.SByte& location, System.SByte value)
  - [Method] static System.Void Write(System.Single& location, System.Single value)
  - [Method] static System.Void Write(System.UInt16& location, System.UInt16 value)
  - [Method] static System.Void Write(System.UInt32& location, System.UInt32 value)
  - [Method] static System.Void Write(System.UInt64& location, System.UInt64 value)
  - [Method] static System.Void Write(System.UIntPtr& location, System.UIntPtr value)

delegate System.Threading.WaitCallback  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object state, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.Threading.WaitHandleCannotBeOpenedException  [mscorlib.dll | kept 3/4, stripped 1]
  - [Ctor] .ctor(System.String message, System.Exception innerException)

delegate System.Threading.WaitOrTimerCallback  [mscorlib.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object state, System.Boolean timedOut, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

```

### `System.Threading.Tasks`（6 个类型）

```text
class System.Threading.Tasks.TaskCanceledException  [mscorlib.dll | kept 3/6, stripped 3]
  - [Ctor] .ctor(System.String message)
  - [Ctor] .ctor(System.String message, System.Exception innerException)
  - [PropertyAccessor] System.Threading.Tasks.Task get_Task()

class System.Threading.Tasks.TaskFactory  [mscorlib.dll | kept 11/79, stripped 68]
  - [Ctor] .ctor(System.Threading.CancellationToken cancellationToken)
  - [Ctor] .ctor(System.Threading.Tasks.TaskCreationOptions creationOptions, System.Threading.Tasks.TaskContinuationOptions continuationOptions)
  - [Ctor] .ctor(System.Threading.Tasks.TaskScheduler scheduler)
  - [PropertyAccessor] System.Threading.CancellationToken get_CancellationToken()
  - [PropertyAccessor] System.Threading.Tasks.TaskContinuationOptions get_ContinuationOptions()
  - [PropertyAccessor] System.Threading.Tasks.TaskCreationOptions get_CreationOptions()
  - [PropertyAccessor] System.Threading.Tasks.TaskScheduler get_Scheduler()
  - [Method] System.Threading.Tasks.Task ContinueWhenAll(System.Threading.Tasks.Task[] tasks, System.Action`1<System.Threading.Tasks.Task[]> continuationAction)
  - [Method] System.Threading.Tasks.Task ContinueWhenAll(System.Threading.Tasks.Task[] tasks, System.Action`1<System.Threading.Tasks.Task[]> continuationAction, System.Threading.CancellationToken cancellationToken)
  - [Method] System.Threading.Tasks.Task ContinueWhenAll(System.Threading.Tasks.Task[] tasks, System.Action`1<System.Threading.Tasks.Task[]> continuationAction, System.Threading.CancellationToken cancellationToken, System.Threading.Tasks.TaskContinuationOptions continuationOptions, System.Threading.Tasks.TaskScheduler scheduler)
  - [Method] System.Threading.Tasks.Task ContinueWhenAll(System.Threading.Tasks.Task[] tasks, System.Action`1<System.Threading.Tasks.Task[]> continuationAction, System.Threading.Tasks.TaskContinuationOptions continuationOptions)
  - [Method] System.Threading.Tasks.Task`1<!!0> ContinueWhenAll<TResult>(System.Threading.Tasks.Task[] tasks, System.Func`2<System.Threading.Tasks.Task[],!!0> continuationFunction)
  - [Method] System.Threading.Tasks.Task`1<!!0> ContinueWhenAll<TResult>(System.Threading.Tasks.Task[] tasks, System.Func`2<System.Threading.Tasks.Task[],!!0> continuationFunction, System.Threading.CancellationToken cancellationToken)
  - [Method] System.Threading.Tasks.Task`1<!!0> ContinueWhenAll<TResult>(System.Threading.Tasks.Task[] tasks, System.Func`2<System.Threading.Tasks.Task[],!!0> continuationFunction, System.Threading.CancellationToken cancellationToken, System.Threading.Tasks.TaskContinuationOptions continuationOptions, System.Threading.Tasks.TaskScheduler scheduler)
  - [Method] System.Threading.Tasks.Task`1<!!0> ContinueWhenAll<TResult>(System.Threading.Tasks.Task[] tasks, System.Func`2<System.Threading.Tasks.Task[],!!0> continuationFunction, System.Threading.Tasks.TaskContinuationOptions continuationOptions)
  - [Method] System.Threading.Tasks.Task ContinueWhenAll<TAntecedentResult>(System.Threading.Tasks.Task`1<!!0>[] tasks, System.Action`1<System.Threading.Tasks.Task`1<!!0>[]> continuationAction)
  - [Method] System.Threading.Tasks.Task ContinueWhenAll<TAntecedentResult>(System.Threading.Tasks.Task`1<!!0>[] tasks, System.Action`1<System.Threading.Tasks.Task`1<!!0>[]> continuationAction, System.Threading.CancellationToken cancellationToken)
  - [Method] System.Threading.Tasks.Task ContinueWhenAll<TAntecedentResult>(System.Threading.Tasks.Task`1<!!0>[] tasks, System.Action`1<System.Threading.Tasks.Task`1<!!0>[]> continuationAction, System.Threading.CancellationToken cancellationToken, System.Threading.Tasks.TaskContinuationOptions continuationOptions, System.Threading.Tasks.TaskScheduler scheduler)
  - [Method] System.Threading.Tasks.Task ContinueWhenAll<TAntecedentResult>(System.Threading.Tasks.Task`1<!!0>[] tasks, System.Action`1<System.Threading.Tasks.Task`1<!!0>[]> continuationAction, System.Threading.Tasks.TaskContinuationOptions continuationOptions)
  - [Method] System.Threading.Tasks.Task`1<!!1> ContinueWhenAll<TAntecedentResult, TResult>(System.Threading.Tasks.Task`1<!!0>[] tasks, System.Func`2<System.Threading.Tasks.Task`1<!!0>[],!!1> continuationFunction)
  - [Method] System.Threading.Tasks.Task`1<!!1> ContinueWhenAll<TAntecedentResult, TResult>(System.Threading.Tasks.Task`1<!!0>[] tasks, System.Func`2<System.Threading.Tasks.Task`1<!!0>[],!!1> continuationFunction, System.Threading.CancellationToken cancellationToken)
  - [Method] System.Threading.Tasks.Task`1<!!1> ContinueWhenAll<TAntecedentResult, TResult>(System.Threading.Tasks.Task`1<!!0>[] tasks, System.Func`2<System.Threading.Tasks.Task`1<!!0>[],!!1> continuationFunction, System.Threading.CancellationToken cancellationToken, System.Threading.Tasks.TaskContinuationOptions continuationOptions, System.Threading.Tasks.TaskScheduler scheduler)
  - [Method] System.Threading.Tasks.Task`1<!!1> ContinueWhenAll<TAntecedentResult, TResult>(System.Threading.Tasks.Task`1<!!0>[] tasks, System.Func`2<System.Threading.Tasks.Task`1<!!0>[],!!1> continuationFunction, System.Threading.Tasks.TaskContinuationOptions continuationOptions)
  - [Method] System.Threading.Tasks.Task ContinueWhenAny(System.Threading.Tasks.Task[] tasks, System.Action`1<System.Threading.Tasks.Task> continuationAction)
  - [Method] System.Threading.Tasks.Task ContinueWhenAny(System.Threading.Tasks.Task[] tasks, System.Action`1<System.Threading.Tasks.Task> continuationAction, System.Threading.CancellationToken cancellationToken)
  - [Method] System.Threading.Tasks.Task ContinueWhenAny(System.Threading.Tasks.Task[] tasks, System.Action`1<System.Threading.Tasks.Task> continuationAction, System.Threading.CancellationToken cancellationToken, System.Threading.Tasks.TaskContinuationOptions continuationOptions, System.Threading.Tasks.TaskScheduler scheduler)
  - [Method] System.Threading.Tasks.Task ContinueWhenAny(System.Threading.Tasks.Task[] tasks, System.Action`1<System.Threading.Tasks.Task> continuationAction, System.Threading.Tasks.TaskContinuationOptions continuationOptions)
  - [Method] System.Threading.Tasks.Task`1<!!0> ContinueWhenAny<TResult>(System.Threading.Tasks.Task[] tasks, System.Func`2<System.Threading.Tasks.Task,!!0> continuationFunction)
  - [Method] System.Threading.Tasks.Task`1<!!0> ContinueWhenAny<TResult>(System.Threading.Tasks.Task[] tasks, System.Func`2<System.Threading.Tasks.Task,!!0> continuationFunction, System.Threading.CancellationToken cancellationToken)
  - [Method] System.Threading.Tasks.Task`1<!!0> ContinueWhenAny<TResult>(System.Threading.Tasks.Task[] tasks, System.Func`2<System.Threading.Tasks.Task,!!0> continuationFunction, System.Threading.CancellationToken cancellationToken, System.Threading.Tasks.TaskContinuationOptions continuationOptions, System.Threading.Tasks.TaskScheduler scheduler)
  - [Method] System.Threading.Tasks.Task`1<!!0> ContinueWhenAny<TResult>(System.Threading.Tasks.Task[] tasks, System.Func`2<System.Threading.Tasks.Task,!!0> continuationFunction, System.Threading.Tasks.TaskContinuationOptions continuationOptions)
  - [Method] System.Threading.Tasks.Task ContinueWhenAny<TAntecedentResult>(System.Threading.Tasks.Task`1<!!0>[] tasks, System.Action`1<System.Threading.Tasks.Task`1<!!0>> continuationAction)
  - [Method] System.Threading.Tasks.Task ContinueWhenAny<TAntecedentResult>(System.Threading.Tasks.Task`1<!!0>[] tasks, System.Action`1<System.Threading.Tasks.Task`1<!!0>> continuationAction, System.Threading.CancellationToken cancellationToken)
  - [Method] System.Threading.Tasks.Task ContinueWhenAny<TAntecedentResult>(System.Threading.Tasks.Task`1<!!0>[] tasks, System.Action`1<System.Threading.Tasks.Task`1<!!0>> continuationAction, System.Threading.CancellationToken cancellationToken, System.Threading.Tasks.TaskContinuationOptions continuationOptions, System.Threading.Tasks.TaskScheduler scheduler)
  - [Method] System.Threading.Tasks.Task ContinueWhenAny<TAntecedentResult>(System.Threading.Tasks.Task`1<!!0>[] tasks, System.Action`1<System.Threading.Tasks.Task`1<!!0>> continuationAction, System.Threading.Tasks.TaskContinuationOptions continuationOptions)
  - [Method] System.Threading.Tasks.Task`1<!!1> ContinueWhenAny<TAntecedentResult, TResult>(System.Threading.Tasks.Task`1<!!0>[] tasks, System.Func`2<System.Threading.Tasks.Task`1<!!0>,!!1> continuationFunction)
  - [Method] System.Threading.Tasks.Task`1<!!1> ContinueWhenAny<TAntecedentResult, TResult>(System.Threading.Tasks.Task`1<!!0>[] tasks, System.Func`2<System.Threading.Tasks.Task`1<!!0>,!!1> continuationFunction, System.Threading.CancellationToken cancellationToken)
  - [Method] System.Threading.Tasks.Task`1<!!1> ContinueWhenAny<TAntecedentResult, TResult>(System.Threading.Tasks.Task`1<!!0>[] tasks, System.Func`2<System.Threading.Tasks.Task`1<!!0>,!!1> continuationFunction, System.Threading.CancellationToken cancellationToken, System.Threading.Tasks.TaskContinuationOptions continuationOptions, System.Threading.Tasks.TaskScheduler scheduler)
  - [Method] System.Threading.Tasks.Task`1<!!1> ContinueWhenAny<TAntecedentResult, TResult>(System.Threading.Tasks.Task`1<!!0>[] tasks, System.Func`2<System.Threading.Tasks.Task`1<!!0>,!!1> continuationFunction, System.Threading.Tasks.TaskContinuationOptions continuationOptions)
  - [Method] System.Threading.Tasks.Task FromAsync(System.Func`3<System.AsyncCallback,System.Object,System.IAsyncResult> beginMethod, System.Action`1<System.IAsyncResult> endMethod, System.Object state)
  - [Method] System.Threading.Tasks.Task FromAsync(System.Func`3<System.AsyncCallback,System.Object,System.IAsyncResult> beginMethod, System.Action`1<System.IAsyncResult> endMethod, System.Object state, System.Threading.Tasks.TaskCreationOptions creationOptions)
  - [Method] System.Threading.Tasks.Task FromAsync(System.IAsyncResult asyncResult, System.Action`1<System.IAsyncResult> endMethod)
  - [Method] System.Threading.Tasks.Task FromAsync(System.IAsyncResult asyncResult, System.Action`1<System.IAsyncResult> endMethod, System.Threading.Tasks.TaskCreationOptions creationOptions)
  - [Method] System.Threading.Tasks.Task FromAsync(System.IAsyncResult asyncResult, System.Action`1<System.IAsyncResult> endMethod, System.Threading.Tasks.TaskCreationOptions creationOptions, System.Threading.Tasks.TaskScheduler scheduler)
  - [Method] System.Threading.Tasks.Task`1<!!0> FromAsync<TResult>(System.Func`3<System.AsyncCallback,System.Object,System.IAsyncResult> beginMethod, System.Func`2<System.IAsyncResult,!!0> endMethod, System.Object state)
  - [Method] System.Threading.Tasks.Task`1<!!0> FromAsync<TResult>(System.Func`3<System.AsyncCallback,System.Object,System.IAsyncResult> beginMethod, System.Func`2<System.IAsyncResult,!!0> endMethod, System.Object state, System.Threading.Tasks.TaskCreationOptions creationOptions)
  - [Method] System.Threading.Tasks.Task`1<!!0> FromAsync<TResult>(System.IAsyncResult asyncResult, System.Func`2<System.IAsyncResult,!!0> endMethod)
  - [Method] System.Threading.Tasks.Task`1<!!0> FromAsync<TResult>(System.IAsyncResult asyncResult, System.Func`2<System.IAsyncResult,!!0> endMethod, System.Threading.Tasks.TaskCreationOptions creationOptions)
  - [Method] System.Threading.Tasks.Task`1<!!0> FromAsync<TResult>(System.IAsyncResult asyncResult, System.Func`2<System.IAsyncResult,!!0> endMethod, System.Threading.Tasks.TaskCreationOptions creationOptions, System.Threading.Tasks.TaskScheduler scheduler)
  - [Method] System.Threading.Tasks.Task`1<!!1> FromAsync<TArg1, TResult>(System.Func`4<!!0,System.AsyncCallback,System.Object,System.IAsyncResult> beginMethod, System.Func`2<System.IAsyncResult,!!1> endMethod, !!0 arg1, System.Object state)
  - [Method] System.Threading.Tasks.Task`1<!!1> FromAsync<TArg1, TResult>(System.Func`4<!!0,System.AsyncCallback,System.Object,System.IAsyncResult> beginMethod, System.Func`2<System.IAsyncResult,!!1> endMethod, !!0 arg1, System.Object state, System.Threading.Tasks.TaskCreationOptions creationOptions)
  - [Method] System.Threading.Tasks.Task FromAsync<TArg1, TArg2, TArg3>(System.Func`6<!!0,!!1,!!2,System.AsyncCallback,System.Object,System.IAsyncResult> beginMethod, System.Action`1<System.IAsyncResult> endMethod, !!0 arg1, !!1 arg2, !!2 arg3, System.Object state)
  - [Method] System.Threading.Tasks.Task FromAsync<TArg1, TArg2, TArg3>(System.Func`6<!!0,!!1,!!2,System.AsyncCallback,System.Object,System.IAsyncResult> beginMethod, System.Action`1<System.IAsyncResult> endMethod, !!0 arg1, !!1 arg2, !!2 arg3, System.Object state, System.Threading.Tasks.TaskCreationOptions creationOptions)
  - [Method] System.Threading.Tasks.Task`1<!!2> FromAsync<TArg1, TArg2, TResult>(System.Func`5<!!0,!!1,System.AsyncCallback,System.Object,System.IAsyncResult> beginMethod, System.Func`2<System.IAsyncResult,!!2> endMethod, !!0 arg1, !!1 arg2, System.Object state)
  - [Method] System.Threading.Tasks.Task`1<!!2> FromAsync<TArg1, TArg2, TResult>(System.Func`5<!!0,!!1,System.AsyncCallback,System.Object,System.IAsyncResult> beginMethod, System.Func`2<System.IAsyncResult,!!2> endMethod, !!0 arg1, !!1 arg2, System.Object state, System.Threading.Tasks.TaskCreationOptions creationOptions)
  - [Method] System.Threading.Tasks.Task`1<!!3> FromAsync<TArg1, TArg2, TArg3, TResult>(System.Func`6<!!0,!!1,!!2,System.AsyncCallback,System.Object,System.IAsyncResult> beginMethod, System.Func`2<System.IAsyncResult,!!3> endMethod, !!0 arg1, !!1 arg2, !!2 arg3, System.Object state)
  - [Method] System.Threading.Tasks.Task`1<!!3> FromAsync<TArg1, TArg2, TArg3, TResult>(System.Func`6<!!0,!!1,!!2,System.AsyncCallback,System.Object,System.IAsyncResult> beginMethod, System.Func`2<System.IAsyncResult,!!3> endMethod, !!0 arg1, !!1 arg2, !!2 arg3, System.Object state, System.Threading.Tasks.TaskCreationOptions creationOptions)
  - [Method] System.Threading.Tasks.Task StartNew(System.Action action)
  - [Method] System.Threading.Tasks.Task StartNew(System.Action action, System.Threading.Tasks.TaskCreationOptions creationOptions)
  - [Method] System.Threading.Tasks.Task StartNew(System.Action`1<System.Object> action, System.Object state)
  - [Method] System.Threading.Tasks.Task StartNew(System.Action`1<System.Object> action, System.Object state, System.Threading.CancellationToken cancellationToken)
  - [Method] System.Threading.Tasks.Task StartNew(System.Action`1<System.Object> action, System.Object state, System.Threading.Tasks.TaskCreationOptions creationOptions)
  - [Method] System.Threading.Tasks.Task`1<!!0> StartNew<TResult>(System.Func`1<!!0> function)
  - [Method] System.Threading.Tasks.Task`1<!!0> StartNew<TResult>(System.Func`1<!!0> function, System.Threading.CancellationToken cancellationToken)
  - [Method] System.Threading.Tasks.Task`1<!!0> StartNew<TResult>(System.Func`1<!!0> function, System.Threading.Tasks.TaskCreationOptions creationOptions)
  - [Method] System.Threading.Tasks.Task`1<!!0> StartNew<TResult>(System.Func`2<System.Object,!!0> function, System.Object state)
  - [Method] System.Threading.Tasks.Task`1<!!0> StartNew<TResult>(System.Func`2<System.Object,!!0> function, System.Object state, System.Threading.CancellationToken cancellationToken)
  - [Method] System.Threading.Tasks.Task`1<!!0> StartNew<TResult>(System.Func`2<System.Object,!!0> function, System.Object state, System.Threading.Tasks.TaskCreationOptions creationOptions)

class System.Threading.Tasks.TaskFactory`1  [mscorlib.dll | kept 5/44, stripped 39]
  - [Ctor] .ctor(System.Threading.CancellationToken cancellationToken)
  - [Ctor] .ctor(System.Threading.Tasks.TaskCreationOptions creationOptions, System.Threading.Tasks.TaskContinuationOptions continuationOptions)
  - [Ctor] .ctor(System.Threading.Tasks.TaskScheduler scheduler)
  - [PropertyAccessor] System.Threading.CancellationToken get_CancellationToken()
  - [PropertyAccessor] System.Threading.Tasks.TaskContinuationOptions get_ContinuationOptions()
  - [PropertyAccessor] System.Threading.Tasks.TaskCreationOptions get_CreationOptions()
  - [PropertyAccessor] System.Threading.Tasks.TaskScheduler get_Scheduler()
  - [Method] System.Threading.Tasks.Task`1<!0> ContinueWhenAll(System.Threading.Tasks.Task[] tasks, System.Func`2<System.Threading.Tasks.Task[],!0> continuationFunction)
  - [Method] System.Threading.Tasks.Task`1<!0> ContinueWhenAll(System.Threading.Tasks.Task[] tasks, System.Func`2<System.Threading.Tasks.Task[],!0> continuationFunction, System.Threading.CancellationToken cancellationToken)
  - [Method] System.Threading.Tasks.Task`1<!0> ContinueWhenAll(System.Threading.Tasks.Task[] tasks, System.Func`2<System.Threading.Tasks.Task[],!0> continuationFunction, System.Threading.CancellationToken cancellationToken, System.Threading.Tasks.TaskContinuationOptions continuationOptions, System.Threading.Tasks.TaskScheduler scheduler)
  - [Method] System.Threading.Tasks.Task`1<!0> ContinueWhenAll(System.Threading.Tasks.Task[] tasks, System.Func`2<System.Threading.Tasks.Task[],!0> continuationFunction, System.Threading.Tasks.TaskContinuationOptions continuationOptions)
  - [Method] System.Threading.Tasks.Task`1<!0> ContinueWhenAll<TAntecedentResult>(System.Threading.Tasks.Task`1<!!0>[] tasks, System.Func`2<System.Threading.Tasks.Task`1<!!0>[],!0> continuationFunction)
  - [Method] System.Threading.Tasks.Task`1<!0> ContinueWhenAll<TAntecedentResult>(System.Threading.Tasks.Task`1<!!0>[] tasks, System.Func`2<System.Threading.Tasks.Task`1<!!0>[],!0> continuationFunction, System.Threading.CancellationToken cancellationToken)
  - [Method] System.Threading.Tasks.Task`1<!0> ContinueWhenAll<TAntecedentResult>(System.Threading.Tasks.Task`1<!!0>[] tasks, System.Func`2<System.Threading.Tasks.Task`1<!!0>[],!0> continuationFunction, System.Threading.CancellationToken cancellationToken, System.Threading.Tasks.TaskContinuationOptions continuationOptions, System.Threading.Tasks.TaskScheduler scheduler)
  - [Method] System.Threading.Tasks.Task`1<!0> ContinueWhenAll<TAntecedentResult>(System.Threading.Tasks.Task`1<!!0>[] tasks, System.Func`2<System.Threading.Tasks.Task`1<!!0>[],!0> continuationFunction, System.Threading.Tasks.TaskContinuationOptions continuationOptions)
  - [Method] System.Threading.Tasks.Task`1<!0> ContinueWhenAny(System.Threading.Tasks.Task[] tasks, System.Func`2<System.Threading.Tasks.Task,!0> continuationFunction)
  - [Method] System.Threading.Tasks.Task`1<!0> ContinueWhenAny(System.Threading.Tasks.Task[] tasks, System.Func`2<System.Threading.Tasks.Task,!0> continuationFunction, System.Threading.CancellationToken cancellationToken)
  - [Method] System.Threading.Tasks.Task`1<!0> ContinueWhenAny(System.Threading.Tasks.Task[] tasks, System.Func`2<System.Threading.Tasks.Task,!0> continuationFunction, System.Threading.CancellationToken cancellationToken, System.Threading.Tasks.TaskContinuationOptions continuationOptions, System.Threading.Tasks.TaskScheduler scheduler)
  - [Method] System.Threading.Tasks.Task`1<!0> ContinueWhenAny(System.Threading.Tasks.Task[] tasks, System.Func`2<System.Threading.Tasks.Task,!0> continuationFunction, System.Threading.Tasks.TaskContinuationOptions continuationOptions)
  - [Method] System.Threading.Tasks.Task`1<!0> ContinueWhenAny<TAntecedentResult>(System.Threading.Tasks.Task`1<!!0>[] tasks, System.Func`2<System.Threading.Tasks.Task`1<!!0>,!0> continuationFunction)
  - [Method] System.Threading.Tasks.Task`1<!0> ContinueWhenAny<TAntecedentResult>(System.Threading.Tasks.Task`1<!!0>[] tasks, System.Func`2<System.Threading.Tasks.Task`1<!!0>,!0> continuationFunction, System.Threading.CancellationToken cancellationToken)
  - [Method] System.Threading.Tasks.Task`1<!0> ContinueWhenAny<TAntecedentResult>(System.Threading.Tasks.Task`1<!!0>[] tasks, System.Func`2<System.Threading.Tasks.Task`1<!!0>,!0> continuationFunction, System.Threading.CancellationToken cancellationToken, System.Threading.Tasks.TaskContinuationOptions continuationOptions, System.Threading.Tasks.TaskScheduler scheduler)
  - [Method] System.Threading.Tasks.Task`1<!0> ContinueWhenAny<TAntecedentResult>(System.Threading.Tasks.Task`1<!!0>[] tasks, System.Func`2<System.Threading.Tasks.Task`1<!!0>,!0> continuationFunction, System.Threading.Tasks.TaskContinuationOptions continuationOptions)
  - [Method] System.Threading.Tasks.Task`1<!0> FromAsync(System.Func`3<System.AsyncCallback,System.Object,System.IAsyncResult> beginMethod, System.Func`2<System.IAsyncResult,!0> endMethod, System.Object state, System.Threading.Tasks.TaskCreationOptions creationOptions)
  - [Method] System.Threading.Tasks.Task`1<!0> FromAsync(System.IAsyncResult asyncResult, System.Func`2<System.IAsyncResult,!0> endMethod)
  - [Method] System.Threading.Tasks.Task`1<!0> FromAsync(System.IAsyncResult asyncResult, System.Func`2<System.IAsyncResult,!0> endMethod, System.Threading.Tasks.TaskCreationOptions creationOptions)
  - [Method] System.Threading.Tasks.Task`1<!0> FromAsync(System.IAsyncResult asyncResult, System.Func`2<System.IAsyncResult,!0> endMethod, System.Threading.Tasks.TaskCreationOptions creationOptions, System.Threading.Tasks.TaskScheduler scheduler)
  - [Method] System.Threading.Tasks.Task`1<!0> FromAsync<TArg1>(System.Func`4<!!0,System.AsyncCallback,System.Object,System.IAsyncResult> beginMethod, System.Func`2<System.IAsyncResult,!0> endMethod, !!0 arg1, System.Object state, System.Threading.Tasks.TaskCreationOptions creationOptions)
  - [Method] System.Threading.Tasks.Task`1<!0> FromAsync<TArg1, TArg2>(System.Func`5<!!0,!!1,System.AsyncCallback,System.Object,System.IAsyncResult> beginMethod, System.Func`2<System.IAsyncResult,!0> endMethod, !!0 arg1, !!1 arg2, System.Object state)
  - [Method] System.Threading.Tasks.Task`1<!0> FromAsync<TArg1, TArg2>(System.Func`5<!!0,!!1,System.AsyncCallback,System.Object,System.IAsyncResult> beginMethod, System.Func`2<System.IAsyncResult,!0> endMethod, !!0 arg1, !!1 arg2, System.Object state, System.Threading.Tasks.TaskCreationOptions creationOptions)
  - [Method] System.Threading.Tasks.Task`1<!0> FromAsync<TArg1, TArg2, TArg3>(System.Func`6<!!0,!!1,!!2,System.AsyncCallback,System.Object,System.IAsyncResult> beginMethod, System.Func`2<System.IAsyncResult,!0> endMethod, !!0 arg1, !!1 arg2, !!2 arg3, System.Object state)
  - [Method] System.Threading.Tasks.Task`1<!0> FromAsync<TArg1, TArg2, TArg3>(System.Func`6<!!0,!!1,!!2,System.AsyncCallback,System.Object,System.IAsyncResult> beginMethod, System.Func`2<System.IAsyncResult,!0> endMethod, !!0 arg1, !!1 arg2, !!2 arg3, System.Object state, System.Threading.Tasks.TaskCreationOptions creationOptions)
  - [Method] System.Threading.Tasks.Task`1<!0> StartNew(System.Func`1<!0> function)
  - [Method] System.Threading.Tasks.Task`1<!0> StartNew(System.Func`1<!0> function, System.Threading.CancellationToken cancellationToken)
  - [Method] System.Threading.Tasks.Task`1<!0> StartNew(System.Func`1<!0> function, System.Threading.CancellationToken cancellationToken, System.Threading.Tasks.TaskCreationOptions creationOptions, System.Threading.Tasks.TaskScheduler scheduler)
  - [Method] System.Threading.Tasks.Task`1<!0> StartNew(System.Func`1<!0> function, System.Threading.Tasks.TaskCreationOptions creationOptions)
  - [Method] System.Threading.Tasks.Task`1<!0> StartNew(System.Func`2<System.Object,!0> function, System.Object state)
  - [Method] System.Threading.Tasks.Task`1<!0> StartNew(System.Func`2<System.Object,!0> function, System.Object state, System.Threading.CancellationToken cancellationToken)
  - [Method] System.Threading.Tasks.Task`1<!0> StartNew(System.Func`2<System.Object,!0> function, System.Object state, System.Threading.Tasks.TaskCreationOptions creationOptions)

class System.Threading.Tasks.TaskScheduler  [mscorlib.dll | kept 9/13, stripped 4]
  - [PropertyAccessor] System.Int32 get_MaximumConcurrencyLevel()
  - [EventAccessor] static System.Void add_UnobservedTaskException(System.EventHandler`1<System.Threading.Tasks.UnobservedTaskExceptionEventArgs> value)
  - [EventAccessor] static System.Void remove_UnobservedTaskException(System.EventHandler`1<System.Threading.Tasks.UnobservedTaskExceptionEventArgs> value)
  - [Method] System.Collections.Generic.IEnumerable`1<System.Threading.Tasks.Task> GetScheduledTasks()

class System.Threading.Tasks.TaskSchedulerException  [mscorlib.dll | kept 3/5, stripped 2]
  - [Ctor] .ctor(System.String message)
  - [Ctor] .ctor(System.String message, System.Exception innerException)

class System.Threading.Tasks.UnobservedTaskExceptionEventArgs  [mscorlib.dll | kept 1/4, stripped 3]
  - [PropertyAccessor] System.AggregateException get_Exception()
  - [PropertyAccessor] System.Boolean get_Observed()
  - [Method] System.Void SetObserved()

```

### `System.Xml`（34 个类型）

```text
class System.Xml.NameTable  [System.Xml.dll | kept 4/5, stripped 1]
  - [Method] System.String Get(System.Char[] key, System.Int32 start, System.Int32 len)

class System.Xml.XmlAttribute  [System.Xml.dll | kept 25/26, stripped 1]
  - [Method] System.Xml.XmlNode ReplaceChild(System.Xml.XmlNode newChild, System.Xml.XmlNode oldChild)

class System.Xml.XmlAttributeCollection  [System.Xml.dll | kept 8/12, stripped 4]
  - [Method] System.Void CopyTo(System.Xml.XmlAttribute[] array, System.Int32 index)
  - [Method] System.Xml.XmlAttribute InsertAfter(System.Xml.XmlAttribute newNode, System.Xml.XmlAttribute refNode)
  - [Method] System.Xml.XmlAttribute InsertBefore(System.Xml.XmlAttribute newNode, System.Xml.XmlAttribute refNode)
  - [Method] System.Xml.XmlAttribute Prepend(System.Xml.XmlAttribute node)

class System.Xml.XmlCDataSection  [System.Xml.dll | kept 8/9, stripped 1]
  - [PropertyAccessor] System.Xml.XmlNode get_PreviousText()

class System.Xml.XmlCharacterData  [System.Xml.dll | kept 7/13, stripped 6]
  - [PropertyAccessor] System.Int32 get_Length()
  - [Method] System.Void AppendData(System.String strData)
  - [Method] System.Void DeleteData(System.Int32 offset, System.Int32 count)
  - [Method] System.Void InsertData(System.Int32 offset, System.String strData)
  - [Method] System.Void ReplaceData(System.Int32 offset, System.Int32 count, System.String strData)
  - [Method] System.String Substring(System.Int32 offset, System.Int32 count)

class System.Xml.XmlConvert  [System.Xml.dll | kept 43/60, stripped 17]
  - [Ctor] .ctor()
  - [Method] static System.String EncodeNmToken(System.String name)
  - [Method] static System.Boolean IsNCNameChar(System.Char ch)
  - [Method] static System.Boolean IsPublicIdChar(System.Char ch)
  - [Method] static System.Boolean IsStartNCNameChar(System.Char ch)
  - [Method] static System.Boolean IsWhitespaceChar(System.Char ch)
  - [Method] static System.Boolean IsXmlChar(System.Char ch)
  - [Method] static System.Boolean IsXmlSurrogatePair(System.Char lowChar, System.Char highChar)
  - [Method] static System.DateTime ToDateTime(System.String s, System.String format)
  - [Method] static System.DateTimeOffset ToDateTimeOffset(System.String s, System.String format)
  - [Method] static System.DateTimeOffset ToDateTimeOffset(System.String s, System.String[] formats)
  - [Method] static System.String ToString(System.DateTime value)
  - [Method] static System.String ToString(System.DateTimeOffset value, System.String format)
  - [Method] static System.String VerifyNMTOKEN(System.String name)
  - [Method] static System.String VerifyPublicId(System.String publicId)
  - [Method] static System.String VerifyWhitespace(System.String content)
  - [Method] static System.String VerifyXmlChars(System.String content)

class System.Xml.XmlDocument  [System.Xml.dll | kept 43/76, stripped 33]
  - [PropertyAccessor] System.String get_InnerXml()
  - [PropertyAccessor] System.Boolean get_PreserveWhitespace()
  - [PropertyAccessor] System.Void set_PreserveWhitespace(System.Boolean value)
  - [PropertyAccessor] System.Xml.Schema.XmlSchemaSet get_Schemas()
  - [EventAccessor] System.Void add_NodeChanged(System.Xml.XmlNodeChangedEventHandler value)
  - [EventAccessor] System.Void remove_NodeChanged(System.Xml.XmlNodeChangedEventHandler value)
  - [EventAccessor] System.Void add_NodeChanging(System.Xml.XmlNodeChangedEventHandler value)
  - [EventAccessor] System.Void remove_NodeChanging(System.Xml.XmlNodeChangedEventHandler value)
  - [EventAccessor] System.Void add_NodeInserted(System.Xml.XmlNodeChangedEventHandler value)
  - [EventAccessor] System.Void remove_NodeInserted(System.Xml.XmlNodeChangedEventHandler value)
  - [EventAccessor] System.Void add_NodeInserting(System.Xml.XmlNodeChangedEventHandler value)
  - [EventAccessor] System.Void remove_NodeInserting(System.Xml.XmlNodeChangedEventHandler value)
  - [EventAccessor] System.Void add_NodeRemoved(System.Xml.XmlNodeChangedEventHandler value)
  - [EventAccessor] System.Void remove_NodeRemoved(System.Xml.XmlNodeChangedEventHandler value)
  - [EventAccessor] System.Void add_NodeRemoving(System.Xml.XmlNodeChangedEventHandler value)
  - [EventAccessor] System.Void remove_NodeRemoving(System.Xml.XmlNodeChangedEventHandler value)
  - [Method] System.Xml.XPath.XPathNavigator CreateNavigator()
  - [Method] System.Xml.XPath.XPathNavigator CreateNavigator(System.Xml.XmlNode node)
  - [Method] System.Xml.XmlNode CreateNode(System.String nodeTypeString, System.String name, System.String namespaceURI)
  - [Method] System.Xml.XmlNode CreateNode(System.Xml.XmlNodeType type, System.String name, System.String namespaceURI)
  - [Method] System.Xml.XmlNode CreateNode(System.Xml.XmlNodeType type, System.String prefix, System.String name, System.String namespaceURI)
  - [Method] System.Xml.XmlElement GetElementById(System.String elementId)
  - [Method] System.Xml.XmlNodeList GetElementsByTagName(System.String name)
  - [Method] System.Xml.XmlNodeList GetElementsByTagName(System.String localName, System.String namespaceURI)
  - [Method] System.Xml.XmlNode ImportNode(System.Xml.XmlNode node, System.Boolean deep)
  - [Method] System.Void Load(System.IO.Stream inStream)
  - [Method] System.Void Load(System.IO.TextReader txtReader)
  - [Method] System.Void Load(System.String filename)
  - [Method] System.Void Save(System.IO.Stream outStream)
  - [Method] System.Void Save(System.IO.TextWriter writer)
  - [Method] System.Void Save(System.String filename)
  - [Method] System.Void Validate(System.Xml.Schema.ValidationEventHandler validationEventHandler)
  - [Method] System.Void Validate(System.Xml.Schema.ValidationEventHandler validationEventHandler, System.Xml.XmlNode nodeToValidate)

class System.Xml.XmlDocumentFragment  [System.Xml.dll | kept 10/11, stripped 1]
  - [PropertyAccessor] System.String get_InnerXml()

class System.Xml.XmlElement  [System.Xml.dll | kept 32/41, stripped 9]
  - [PropertyAccessor] System.String get_InnerXml()
  - [Method] System.Xml.XmlNodeList GetElementsByTagName(System.String name)
  - [Method] System.Xml.XmlNodeList GetElementsByTagName(System.String localName, System.String namespaceURI)
  - [Method] System.Boolean HasAttribute(System.String localName, System.String namespaceURI)
  - [Method] System.Void RemoveAttribute(System.String name)
  - [Method] System.Void RemoveAttribute(System.String localName, System.String namespaceURI)
  - [Method] System.Xml.XmlNode RemoveAttributeAt(System.Int32 i)
  - [Method] System.Xml.XmlAttribute RemoveAttributeNode(System.String localName, System.String namespaceURI)
  - [Method] System.Xml.XmlAttribute RemoveAttributeNode(System.Xml.XmlAttribute oldAttr)

class System.Xml.XmlEntity  [System.Xml.dll | kept 12/16, stripped 4]
  - [PropertyAccessor] System.String get_InnerXml()
  - [PropertyAccessor] System.String get_NotationName()
  - [PropertyAccessor] System.String get_OuterXml()
  - [PropertyAccessor] System.String get_PublicId()

class System.Xml.XmlException  [System.Xml.dll | kept 9/10, stripped 1]
  - [PropertyAccessor] System.String get_SourceUri()

class System.Xml.XmlImplementation  [System.Xml.dll | kept 3/4, stripped 1]
  - [Method] System.Boolean HasFeature(System.String strFeature, System.String strVersion)

class System.Xml.XmlNameTable  [System.Xml.dll | kept 4/5, stripped 1]
  - [Method] System.String Get(System.Char[] array, System.Int32 offset, System.Int32 length)

class System.Xml.XmlNamedNodeMap  [System.Xml.dll | kept 4/8, stripped 4]
  - [Method] System.Xml.XmlNode GetNamedItem(System.String localName, System.String namespaceURI)
  - [Method] System.Xml.XmlNode Item(System.Int32 index)
  - [Method] System.Xml.XmlNode RemoveNamedItem(System.String name)
  - [Method] System.Xml.XmlNode RemoveNamedItem(System.String localName, System.String namespaceURI)

class System.Xml.XmlNamespaceManager  [System.Xml.dll | kept 11/12, stripped 1]
  - [Method] System.Boolean HasNamespace(System.String prefix)

class System.Xml.XmlNode  [System.Xml.dll | kept 34/49, stripped 15]
  - [PropertyAccessor] System.String get_InnerXml()
  - [PropertyAccessor] System.Xml.XmlElement get_Item(System.String name)
  - [PropertyAccessor] System.Xml.XmlElement get_Item(System.String localname, System.String ns)
  - [PropertyAccessor] System.String get_OuterXml()
  - [PropertyAccessor] System.Xml.XmlNode get_PreviousText()
  - [Method] System.Xml.XmlNode Clone()
  - [Method] System.Xml.XPath.XPathNavigator CreateNavigator()
  - [Method] System.String GetNamespaceOfPrefix(System.String prefix)
  - [Method] System.Void Normalize()
  - [Method] System.Xml.XmlNode ReplaceChild(System.Xml.XmlNode newChild, System.Xml.XmlNode oldChild)
  - [Method] System.Xml.XmlNodeList SelectNodes(System.String xpath)
  - [Method] System.Xml.XmlNodeList SelectNodes(System.String xpath, System.Xml.XmlNamespaceManager nsmgr)
  - [Method] System.Xml.XmlNode SelectSingleNode(System.String xpath)
  - [Method] System.Xml.XmlNode SelectSingleNode(System.String xpath, System.Xml.XmlNamespaceManager nsmgr)
  - [Method] System.Boolean Supports(System.String feature, System.String version)

class System.Xml.XmlNodeChangedEventArgs  [System.Xml.dll | kept 2/7, stripped 5]
  - [PropertyAccessor] System.Xml.XmlNode get_NewParent()
  - [PropertyAccessor] System.String get_NewValue()
  - [PropertyAccessor] System.Xml.XmlNode get_Node()
  - [PropertyAccessor] System.Xml.XmlNode get_OldParent()
  - [PropertyAccessor] System.String get_OldValue()

delegate System.Xml.XmlNodeChangedEventHandler  [System.Xml.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object sender, System.Xml.XmlNodeChangedEventArgs e, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.Xml.XmlNodeReader  [System.Xml.dll | kept 35/42, stripped 7]
  - [PropertyAccessor] System.Boolean get_CanReadBinaryContent()
  - [PropertyAccessor] System.Boolean get_HasValue()
  - [Method] System.Boolean MoveToAttribute(System.String name, System.String namespaceURI)
  - [Method] System.Int32 ReadContentAsBase64(System.Byte[] buffer, System.Int32 index, System.Int32 count)
  - [Method] System.Int32 ReadContentAsBinHex(System.Byte[] buffer, System.Int32 index, System.Int32 count)
  - [Method] System.Int32 ReadElementContentAsBase64(System.Byte[] buffer, System.Int32 index, System.Int32 count)
  - [Method] System.Int32 ReadElementContentAsBinHex(System.Byte[] buffer, System.Int32 index, System.Int32 count)

class System.Xml.XmlNotation  [System.Xml.dll | kept 8/12, stripped 4]
  - [PropertyAccessor] System.String get_InnerXml()
  - [PropertyAccessor] System.String get_OuterXml()
  - [PropertyAccessor] System.String get_PublicId()
  - [PropertyAccessor] System.String get_SystemId()

class System.Xml.XmlParserContext  [System.Xml.dll | kept 13/24, stripped 11]
  - [Ctor] .ctor(System.Xml.XmlNameTable nt, System.Xml.XmlNamespaceManager nsMgr, System.String xmlLang, System.Xml.XmlSpace xmlSpace, System.Text.Encoding enc)
  - [PropertyAccessor] System.Void set_BaseURI(System.String value)
  - [PropertyAccessor] System.Void set_DocTypeName(System.String value)
  - [PropertyAccessor] System.Void set_Encoding(System.Text.Encoding value)
  - [PropertyAccessor] System.Void set_InternalSubset(System.String value)
  - [PropertyAccessor] System.Void set_NamespaceManager(System.Xml.XmlNamespaceManager value)
  - [PropertyAccessor] System.Void set_NameTable(System.Xml.XmlNameTable value)
  - [PropertyAccessor] System.Void set_PublicId(System.String value)
  - [PropertyAccessor] System.Void set_SystemId(System.String value)
  - [PropertyAccessor] System.Void set_XmlLang(System.String value)
  - [PropertyAccessor] System.Void set_XmlSpace(System.Xml.XmlSpace value)

class System.Xml.XmlProcessingInstruction  [System.Xml.dll | kept 12/14, stripped 2]
  - [PropertyAccessor] System.String get_Data()
  - [PropertyAccessor] System.String get_Target()

class System.Xml.XmlReader  [System.Xml.dll | kept 50/134, stripped 84]
  - [PropertyAccessor] System.Boolean get_CanReadBinaryContent()
  - [PropertyAccessor] System.Boolean get_HasValue()
  - [PropertyAccessor] System.String get_Item(System.Int32 i)
  - [PropertyAccessor] System.String get_Item(System.String name)
  - [PropertyAccessor] System.String get_Item(System.String name, System.String namespaceURI)
  - [Method] static System.Xml.XmlReader Create(System.IO.Stream input)
  - [Method] static System.Xml.XmlReader Create(System.IO.Stream input, System.Xml.XmlReaderSettings settings)
  - [Method] static System.Xml.XmlReader Create(System.IO.Stream input, System.Xml.XmlReaderSettings settings, System.Xml.XmlParserContext inputContext)
  - [Method] static System.Xml.XmlReader Create(System.IO.TextReader input)
  - [Method] static System.Xml.XmlReader Create(System.IO.TextReader input, System.Xml.XmlReaderSettings settings)
  - [Method] static System.Xml.XmlReader Create(System.IO.TextReader input, System.Xml.XmlReaderSettings settings, System.Xml.XmlParserContext inputContext)
  - [Method] static System.Xml.XmlReader Create(System.String inputUri)
  - [Method] static System.Xml.XmlReader Create(System.String inputUri, System.Xml.XmlReaderSettings settings)
  - [Method] static System.Xml.XmlReader Create(System.String inputUri, System.Xml.XmlReaderSettings settings, System.Xml.XmlParserContext inputContext)
  - [Method] static System.Xml.XmlReader Create(System.Xml.XmlReader reader, System.Xml.XmlReaderSettings settings)
  - [Method] System.Threading.Tasks.Task`1<System.String> GetValueAsync()
  - [Method] static System.Boolean IsName(System.String str)
  - [Method] static System.Boolean IsNameToken(System.String str)
  - [Method] System.Boolean IsStartElement()
  - [Method] System.Boolean IsStartElement(System.String name)
  - [Method] System.Boolean MoveToAttribute(System.String name, System.String ns)
  - [Method] System.Threading.Tasks.Task`1<System.Xml.XmlNodeType> MoveToContentAsync()
  - [Method] System.Threading.Tasks.Task`1<System.Boolean> ReadAsync()
  - [Method] System.Object ReadContentAs(System.Type returnType, System.Xml.IXmlNamespaceResolver namespaceResolver)
  - [Method] System.Threading.Tasks.Task`1<System.Object> ReadContentAsAsync(System.Type returnType, System.Xml.IXmlNamespaceResolver namespaceResolver)
  - [Method] System.Int32 ReadContentAsBase64(System.Byte[] buffer, System.Int32 index, System.Int32 count)
  - [Method] System.Threading.Tasks.Task`1<System.Int32> ReadContentAsBase64Async(System.Byte[] buffer, System.Int32 index, System.Int32 count)
  - [Method] System.Int32 ReadContentAsBinHex(System.Byte[] buffer, System.Int32 index, System.Int32 count)
  - [Method] System.Threading.Tasks.Task`1<System.Int32> ReadContentAsBinHexAsync(System.Byte[] buffer, System.Int32 index, System.Int32 count)
  - [Method] System.Boolean ReadContentAsBoolean()
  - [Method] System.DateTime ReadContentAsDateTime()
  - [Method] System.DateTimeOffset ReadContentAsDateTimeOffset()
  - [Method] System.Decimal ReadContentAsDecimal()
  - [Method] System.Double ReadContentAsDouble()
  - [Method] System.Single ReadContentAsFloat()
  - [Method] System.Int32 ReadContentAsInt()
  - [Method] System.Int64 ReadContentAsLong()
  - [Method] System.Object ReadContentAsObject()
  - [Method] System.Threading.Tasks.Task`1<System.Object> ReadContentAsObjectAsync()
  - [Method] System.String ReadContentAsString()
  - [Method] System.Threading.Tasks.Task`1<System.String> ReadContentAsStringAsync()
  - [Method] System.Object ReadElementContentAs(System.Type returnType, System.Xml.IXmlNamespaceResolver namespaceResolver)
  - [Method] System.Object ReadElementContentAs(System.Type returnType, System.Xml.IXmlNamespaceResolver namespaceResolver, System.String localName, System.String namespaceURI)
  - [Method] System.Threading.Tasks.Task`1<System.Object> ReadElementContentAsAsync(System.Type returnType, System.Xml.IXmlNamespaceResolver namespaceResolver)
  - [Method] System.Int32 ReadElementContentAsBase64(System.Byte[] buffer, System.Int32 index, System.Int32 count)
  - [Method] System.Threading.Tasks.Task`1<System.Int32> ReadElementContentAsBase64Async(System.Byte[] buffer, System.Int32 index, System.Int32 count)
  - [Method] System.Int32 ReadElementContentAsBinHex(System.Byte[] buffer, System.Int32 index, System.Int32 count)
  - [Method] System.Threading.Tasks.Task`1<System.Int32> ReadElementContentAsBinHexAsync(System.Byte[] buffer, System.Int32 index, System.Int32 count)
  - [Method] System.Boolean ReadElementContentAsBoolean()
  - [Method] System.Boolean ReadElementContentAsBoolean(System.String localName, System.String namespaceURI)
  - [Method] System.DateTime ReadElementContentAsDateTime()
  - [Method] System.DateTime ReadElementContentAsDateTime(System.String localName, System.String namespaceURI)
  - [Method] System.Decimal ReadElementContentAsDecimal()
  - [Method] System.Decimal ReadElementContentAsDecimal(System.String localName, System.String namespaceURI)
  - [Method] System.Double ReadElementContentAsDouble()
  - [Method] System.Double ReadElementContentAsDouble(System.String localName, System.String namespaceURI)
  - [Method] System.Single ReadElementContentAsFloat()
  - [Method] System.Single ReadElementContentAsFloat(System.String localName, System.String namespaceURI)
  - [Method] System.Int32 ReadElementContentAsInt()
  - [Method] System.Int32 ReadElementContentAsInt(System.String localName, System.String namespaceURI)
  - [Method] System.Int64 ReadElementContentAsLong()
  - [Method] System.Int64 ReadElementContentAsLong(System.String localName, System.String namespaceURI)
  - [Method] System.Object ReadElementContentAsObject()
  - [Method] System.Object ReadElementContentAsObject(System.String localName, System.String namespaceURI)
  - [Method] System.Threading.Tasks.Task`1<System.Object> ReadElementContentAsObjectAsync()
  - [Method] System.String ReadElementContentAsString()
  - [Method] System.String ReadElementContentAsString(System.String localName, System.String namespaceURI)
  - [Method] System.Threading.Tasks.Task`1<System.String> ReadElementContentAsStringAsync()
  - [Method] System.String ReadElementString(System.String name)
  - [Method] System.String ReadElementString(System.String localname, System.String ns)
  - [Method] System.Threading.Tasks.Task`1<System.String> ReadInnerXmlAsync()
  - [Method] System.String ReadOuterXml()
  - [Method] System.Threading.Tasks.Task`1<System.String> ReadOuterXmlAsync()
  - [Method] System.Void ReadStartElement(System.String name)
  - [Method] System.Void ReadStartElement(System.String localname, System.String ns)
  - [Method] System.Xml.XmlReader ReadSubtree()
  - [Method] System.Boolean ReadToDescendant(System.String name)
  - [Method] System.Boolean ReadToDescendant(System.String localName, System.String namespaceURI)
  - [Method] System.Boolean ReadToFollowing(System.String name)
  - [Method] System.Boolean ReadToFollowing(System.String localName, System.String namespaceURI)
  - [Method] System.Boolean ReadToNextSibling(System.String name)
  - [Method] System.Boolean ReadToNextSibling(System.String localName, System.String namespaceURI)
  - [Method] System.Threading.Tasks.Task`1<System.Int32> ReadValueChunkAsync(System.Char[] buffer, System.Int32 index, System.Int32 count)
  - [Method] System.Threading.Tasks.Task SkipAsync()

class System.Xml.XmlReaderSettings  [System.Xml.dll | kept 35/40, stripped 5]
  - [PropertyAccessor] System.Boolean get_ProhibitDtd()
  - [PropertyAccessor] System.Void set_ProhibitDtd(System.Boolean value)
  - [EventAccessor] System.Void add_ValidationEventHandler(System.Xml.Schema.ValidationEventHandler value)
  - [EventAccessor] System.Void remove_ValidationEventHandler(System.Xml.Schema.ValidationEventHandler value)
  - [Method] System.Void Reset()

class System.Xml.XmlResolver  [System.Xml.dll | kept 5/6, stripped 1]
  - [PropertyAccessor] System.Void set_Credentials(System.Net.ICredentials value)

class System.Xml.XmlSignificantWhitespace  [System.Xml.dll | kept 10/11, stripped 1]
  - [PropertyAccessor] System.Xml.XmlNode get_PreviousText()

class System.Xml.XmlText  [System.Xml.dll | kept 10/12, stripped 2]
  - [PropertyAccessor] System.Xml.XmlNode get_PreviousText()
  - [Method] System.Xml.XmlText SplitText(System.Int32 offset)

class System.Xml.XmlTextReader  [System.Xml.dll | kept 47/78, stripped 31]
  - [Ctor] .ctor()
  - [Ctor] .ctor(System.IO.Stream input, System.Xml.XmlNameTable nt)
  - [Ctor] .ctor(System.IO.Stream xmlFragment, System.Xml.XmlNodeType fragType, System.Xml.XmlParserContext context)
  - [Ctor] .ctor(System.String url)
  - [Ctor] .ctor(System.String url, System.IO.Stream input)
  - [Ctor] .ctor(System.String url, System.IO.TextReader input)
  - [Ctor] .ctor(System.String url, System.IO.TextReader input, System.Xml.XmlNameTable nt)
  - [Ctor] .ctor(System.String url, System.Xml.XmlNameTable nt)
  - [Ctor] .ctor(System.String xmlFragment, System.Xml.XmlNodeType fragType, System.Xml.XmlParserContext context)
  - [Ctor] .ctor(System.Xml.XmlNameTable nt)
  - [PropertyAccessor] System.Boolean get_CanReadBinaryContent()
  - [PropertyAccessor] System.Xml.DtdProcessing get_DtdProcessing()
  - [PropertyAccessor] System.Void set_DtdProcessing(System.Xml.DtdProcessing value)
  - [PropertyAccessor] System.Text.Encoding get_Encoding()
  - [PropertyAccessor] System.Xml.EntityHandling get_EntityHandling()
  - [PropertyAccessor] System.Boolean get_HasValue()
  - [PropertyAccessor] System.Void set_Namespaces(System.Boolean value)
  - [PropertyAccessor] System.Boolean get_ProhibitDtd()
  - [PropertyAccessor] System.Void set_ProhibitDtd(System.Boolean value)
  - [PropertyAccessor] System.Xml.WhitespaceHandling get_WhitespaceHandling()
  - [Method] System.Collections.Generic.IDictionary`2<System.String,System.String> GetNamespacesInScope(System.Xml.XmlNamespaceScope scope)
  - [Method] System.IO.TextReader GetRemainder()
  - [Method] System.Boolean MoveToAttribute(System.String localName, System.String namespaceURI)
  - [Method] System.Int32 ReadBase64(System.Byte[] array, System.Int32 offset, System.Int32 len)
  - [Method] System.Int32 ReadBinHex(System.Byte[] array, System.Int32 offset, System.Int32 len)
  - [Method] System.Int32 ReadChars(System.Char[] buffer, System.Int32 index, System.Int32 count)
  - [Method] System.Int32 ReadContentAsBase64(System.Byte[] buffer, System.Int32 index, System.Int32 count)
  - [Method] System.Int32 ReadContentAsBinHex(System.Byte[] buffer, System.Int32 index, System.Int32 count)
  - [Method] System.Int32 ReadElementContentAsBase64(System.Byte[] buffer, System.Int32 index, System.Int32 count)
  - [Method] System.Int32 ReadElementContentAsBinHex(System.Byte[] buffer, System.Int32 index, System.Int32 count)
  - [Method] System.Void ResetState()

class System.Xml.XmlTextWriter  [System.Xml.dll | kept 33/45, stripped 12]
  - [PropertyAccessor] System.Xml.Formatting get_Formatting()
  - [PropertyAccessor] System.Int32 get_Indentation()
  - [PropertyAccessor] System.Void set_Indentation(System.Int32 value)
  - [PropertyAccessor] System.Char get_IndentChar()
  - [PropertyAccessor] System.Void set_IndentChar(System.Char value)
  - [PropertyAccessor] System.Boolean get_Namespaces()
  - [PropertyAccessor] System.Char get_QuoteChar()
  - [PropertyAccessor] System.String get_XmlLang()
  - [PropertyAccessor] System.Xml.XmlSpace get_XmlSpace()
  - [Method] System.Void WriteName(System.String name)
  - [Method] System.Void WriteNmToken(System.String name)
  - [Method] System.Void WriteQualifiedName(System.String localName, System.String ns)

class System.Xml.XmlUrlResolver  [System.Xml.dll | kept 4/7, stripped 3]
  - [PropertyAccessor] System.Void set_CachePolicy(System.Net.Cache.RequestCachePolicy value)
  - [PropertyAccessor] System.Void set_Credentials(System.Net.ICredentials value)
  - [PropertyAccessor] System.Void set_Proxy(System.Net.IWebProxy value)

class System.Xml.XmlValidatingReader  [System.Xml.dll | kept 33/59, stripped 26]
  - [Ctor] .ctor(System.IO.Stream xmlFragment, System.Xml.XmlNodeType fragType, System.Xml.XmlParserContext context)
  - [Ctor] .ctor(System.String xmlFragment, System.Xml.XmlNodeType fragType, System.Xml.XmlParserContext context)
  - [Ctor] .ctor(System.Xml.XmlReader reader)
  - [PropertyAccessor] System.Boolean get_CanReadBinaryContent()
  - [PropertyAccessor] System.Text.Encoding get_Encoding()
  - [PropertyAccessor] System.Xml.EntityHandling get_EntityHandling()
  - [PropertyAccessor] System.Void set_EntityHandling(System.Xml.EntityHandling value)
  - [PropertyAccessor] System.Boolean get_HasValue()
  - [PropertyAccessor] System.Int32 get_LineNumber()
  - [PropertyAccessor] System.Int32 get_LinePosition()
  - [PropertyAccessor] System.Void set_Namespaces(System.Boolean value)
  - [PropertyAccessor] System.Xml.XmlReader get_Reader()
  - [PropertyAccessor] System.Xml.Schema.XmlSchemaCollection get_Schemas()
  - [PropertyAccessor] System.Object get_SchemaType()
  - [PropertyAccessor] System.Xml.ValidationType get_ValidationType()
  - [PropertyAccessor] System.Void set_ValidationType(System.Xml.ValidationType value)
  - [PropertyAccessor] System.Void set_XmlResolver(System.Xml.XmlResolver value)
  - [EventAccessor] System.Void add_ValidationEventHandler(System.Xml.Schema.ValidationEventHandler value)
  - [EventAccessor] System.Void remove_ValidationEventHandler(System.Xml.Schema.ValidationEventHandler value)
  - [Method] System.Boolean HasLineInfo()
  - [Method] System.Boolean MoveToAttribute(System.String localName, System.String namespaceURI)
  - [Method] System.Int32 ReadContentAsBase64(System.Byte[] buffer, System.Int32 index, System.Int32 count)
  - [Method] System.Int32 ReadContentAsBinHex(System.Byte[] buffer, System.Int32 index, System.Int32 count)
  - [Method] System.Int32 ReadElementContentAsBase64(System.Byte[] buffer, System.Int32 index, System.Int32 count)
  - [Method] System.Int32 ReadElementContentAsBinHex(System.Byte[] buffer, System.Int32 index, System.Int32 count)
  - [Method] System.Object ReadTypedValue()

class System.Xml.XmlWhitespace  [System.Xml.dll | kept 10/11, stripped 1]
  - [PropertyAccessor] System.Xml.XmlNode get_PreviousText()

class System.Xml.XmlWriter  [System.Xml.dll | kept 39/99, stripped 60]
  - [PropertyAccessor] System.Xml.XmlWriterSettings get_Settings()
  - [PropertyAccessor] System.String get_XmlLang()
  - [PropertyAccessor] System.Xml.XmlSpace get_XmlSpace()
  - [Method] static System.Xml.XmlWriter Create(System.IO.Stream output)
  - [Method] static System.Xml.XmlWriter Create(System.IO.TextWriter output)
  - [Method] static System.Xml.XmlWriter Create(System.String outputFileName)
  - [Method] static System.Xml.XmlWriter Create(System.String outputFileName, System.Xml.XmlWriterSettings settings)
  - [Method] static System.Xml.XmlWriter Create(System.Text.StringBuilder output)
  - [Method] static System.Xml.XmlWriter Create(System.Text.StringBuilder output, System.Xml.XmlWriterSettings settings)
  - [Method] static System.Xml.XmlWriter Create(System.Xml.XmlWriter output)
  - [Method] static System.Xml.XmlWriter Create(System.Xml.XmlWriter output, System.Xml.XmlWriterSettings settings)
  - [Method] System.Threading.Tasks.Task FlushAsync()
  - [Method] System.Threading.Tasks.Task WriteAttributesAsync(System.Xml.XmlReader reader, System.Boolean defattr)
  - [Method] System.Threading.Tasks.Task WriteAttributeStringAsync(System.String prefix, System.String localName, System.String ns, System.String value)
  - [Method] System.Threading.Tasks.Task WriteBase64Async(System.Byte[] buffer, System.Int32 index, System.Int32 count)
  - [Method] System.Threading.Tasks.Task WriteBinHexAsync(System.Byte[] buffer, System.Int32 index, System.Int32 count)
  - [Method] System.Threading.Tasks.Task WriteCDataAsync(System.String text)
  - [Method] System.Threading.Tasks.Task WriteCharEntityAsync(System.Char ch)
  - [Method] System.Threading.Tasks.Task WriteCharsAsync(System.Char[] buffer, System.Int32 index, System.Int32 count)
  - [Method] System.Threading.Tasks.Task WriteCommentAsync(System.String text)
  - [Method] System.Threading.Tasks.Task WriteDocTypeAsync(System.String name, System.String pubid, System.String sysid, System.String subset)
  - [Method] System.Void WriteElementString(System.String localName, System.String value)
  - [Method] System.Void WriteElementString(System.String prefix, System.String localName, System.String ns, System.String value)
  - [Method] System.Threading.Tasks.Task WriteElementStringAsync(System.String prefix, System.String localName, System.String ns, System.String value)
  - [Method] System.Threading.Tasks.Task WriteEndAttributeAsync()
  - [Method] System.Threading.Tasks.Task WriteEndDocumentAsync()
  - [Method] System.Threading.Tasks.Task WriteEndElementAsync()
  - [Method] System.Threading.Tasks.Task WriteEntityRefAsync(System.String name)
  - [Method] System.Threading.Tasks.Task WriteFullEndElementAsync()
  - [Method] System.Void WriteName(System.String name)
  - [Method] System.Threading.Tasks.Task WriteNameAsync(System.String name)
  - [Method] System.Void WriteNmToken(System.String name)
  - [Method] System.Threading.Tasks.Task WriteNmTokenAsync(System.String name)
  - [Method] System.Void WriteNode(System.Xml.XPath.XPathNavigator navigator, System.Boolean defattr)
  - [Method] System.Threading.Tasks.Task WriteNodeAsync(System.Xml.XmlReader reader, System.Boolean defattr)
  - [Method] System.Threading.Tasks.Task WriteNodeAsync(System.Xml.XPath.XPathNavigator navigator, System.Boolean defattr)
  - [Method] System.Threading.Tasks.Task WriteProcessingInstructionAsync(System.String name, System.String text)
  - [Method] System.Void WriteQualifiedName(System.String localName, System.String ns)
  - [Method] System.Threading.Tasks.Task WriteQualifiedNameAsync(System.String localName, System.String ns)
  - [Method] System.Threading.Tasks.Task WriteRawAsync(System.Char[] buffer, System.Int32 index, System.Int32 count)
  - [Method] System.Threading.Tasks.Task WriteRawAsync(System.String data)
  - [Method] System.Void WriteStartAttribute(System.String localName)
  - [Method] System.Void WriteStartAttribute(System.String localName, System.String ns)
  - [Method] System.Threading.Tasks.Task WriteStartAttributeAsync(System.String prefix, System.String localName, System.String ns)
  - [Method] System.Threading.Tasks.Task WriteStartDocumentAsync()
  - [Method] System.Threading.Tasks.Task WriteStartDocumentAsync(System.Boolean standalone)
  - [Method] System.Void WriteStartElement(System.String localName)
  - [Method] System.Threading.Tasks.Task WriteStartElementAsync(System.String prefix, System.String localName, System.String ns)
  - [Method] System.Threading.Tasks.Task WriteStringAsync(System.String text)
  - [Method] System.Threading.Tasks.Task WriteSurrogateCharEntityAsync(System.Char lowChar, System.Char highChar)
  - [Method] System.Void WriteValue(System.Boolean value)
  - [Method] System.Void WriteValue(System.DateTime value)
  - [Method] System.Void WriteValue(System.DateTimeOffset value)
  - [Method] System.Void WriteValue(System.Decimal value)
  - [Method] System.Void WriteValue(System.Double value)
  - [Method] System.Void WriteValue(System.Int32 value)
  - [Method] System.Void WriteValue(System.Int64 value)
  - [Method] System.Void WriteValue(System.Object value)
  - [Method] System.Void WriteValue(System.Single value)
  - [Method] System.Threading.Tasks.Task WriteWhitespaceAsync(System.String ws)

class System.Xml.XmlWriterSettings  [System.Xml.dll | kept 21/32, stripped 11]
  - [PropertyAccessor] System.Void set_Async(System.Boolean value)
  - [PropertyAccessor] System.Void set_CheckCharacters(System.Boolean value)
  - [PropertyAccessor] System.Void set_CloseOutput(System.Boolean value)
  - [PropertyAccessor] System.Void set_DoNotEscapeUriAttributes(System.Boolean value)
  - [PropertyAccessor] System.Void set_Encoding(System.Text.Encoding value)
  - [PropertyAccessor] System.Void set_IndentChars(System.String value)
  - [PropertyAccessor] System.Void set_NewLineChars(System.String value)
  - [PropertyAccessor] System.Void set_NewLineHandling(System.Xml.NewLineHandling value)
  - [PropertyAccessor] System.Void set_NewLineOnAttributes(System.Boolean value)
  - [PropertyAccessor] System.Void set_WriteEndDocumentOnClose(System.Boolean value)
  - [Method] System.Void Reset()

```

### `System.Xml.Linq`（14 个类型）

```text
class System.Xml.Linq.XAttribute  [System.Xml.Linq.dll | kept 7/38, stripped 31]
  - [PropertyAccessor] static System.Collections.Generic.IEnumerable`1<System.Xml.Linq.XAttribute> get_EmptySequence()
  - [PropertyAccessor] System.Xml.Linq.XAttribute get_NextAttribute()
  - [PropertyAccessor] System.Xml.Linq.XAttribute get_PreviousAttribute()
  - [PropertyAccessor] System.Void set_Value(System.String value)
  - [Method] static System.Boolean op_Explicit(System.Xml.Linq.XAttribute attribute)
  - [Method] static System.DateTime op_Explicit(System.Xml.Linq.XAttribute attribute)
  - [Method] static System.DateTimeOffset op_Explicit(System.Xml.Linq.XAttribute attribute)
  - [Method] static System.Decimal op_Explicit(System.Xml.Linq.XAttribute attribute)
  - [Method] static System.Double op_Explicit(System.Xml.Linq.XAttribute attribute)
  - [Method] static System.Guid op_Explicit(System.Xml.Linq.XAttribute attribute)
  - [Method] static System.Int32 op_Explicit(System.Xml.Linq.XAttribute attribute)
  - [Method] static System.Int64 op_Explicit(System.Xml.Linq.XAttribute attribute)
  - [Method] static System.Nullable`1<System.Boolean> op_Explicit(System.Xml.Linq.XAttribute attribute)
  - [Method] static System.Nullable`1<System.DateTime> op_Explicit(System.Xml.Linq.XAttribute attribute)
  - [Method] static System.Nullable`1<System.DateTimeOffset> op_Explicit(System.Xml.Linq.XAttribute attribute)
  - [Method] static System.Nullable`1<System.Decimal> op_Explicit(System.Xml.Linq.XAttribute attribute)
  - [Method] static System.Nullable`1<System.Double> op_Explicit(System.Xml.Linq.XAttribute attribute)
  - [Method] static System.Nullable`1<System.Guid> op_Explicit(System.Xml.Linq.XAttribute attribute)
  - [Method] static System.Nullable`1<System.Int32> op_Explicit(System.Xml.Linq.XAttribute attribute)
  - [Method] static System.Nullable`1<System.Int64> op_Explicit(System.Xml.Linq.XAttribute attribute)
  - [Method] static System.Nullable`1<System.Single> op_Explicit(System.Xml.Linq.XAttribute attribute)
  - [Method] static System.Nullable`1<System.TimeSpan> op_Explicit(System.Xml.Linq.XAttribute attribute)
  - [Method] static System.Nullable`1<System.UInt32> op_Explicit(System.Xml.Linq.XAttribute attribute)
  - [Method] static System.Nullable`1<System.UInt64> op_Explicit(System.Xml.Linq.XAttribute attribute)
  - [Method] static System.Single op_Explicit(System.Xml.Linq.XAttribute attribute)
  - [Method] static System.String op_Explicit(System.Xml.Linq.XAttribute attribute)
  - [Method] static System.TimeSpan op_Explicit(System.Xml.Linq.XAttribute attribute)
  - [Method] static System.UInt32 op_Explicit(System.Xml.Linq.XAttribute attribute)
  - [Method] static System.UInt64 op_Explicit(System.Xml.Linq.XAttribute attribute)
  - [Method] System.Void Remove()
  - [Method] System.Void SetValue(System.Object value)

class System.Xml.Linq.XComment  [System.Xml.Linq.dll | kept 5/6, stripped 1]
  - [PropertyAccessor] System.Void set_Value(System.String value)

class System.Xml.Linq.XContainer  [System.Xml.Linq.dll | kept 3/17, stripped 14]
  - [PropertyAccessor] System.Xml.Linq.XNode get_FirstNode()
  - [Method] System.Void Add(System.Object[] content)
  - [Method] System.Void AddFirst(System.Object content)
  - [Method] System.Void AddFirst(System.Object[] content)
  - [Method] System.Xml.XmlWriter CreateWriter()
  - [Method] System.Collections.Generic.IEnumerable`1<System.Xml.Linq.XNode> DescendantNodes()
  - [Method] System.Collections.Generic.IEnumerable`1<System.Xml.Linq.XElement> Descendants()
  - [Method] System.Collections.Generic.IEnumerable`1<System.Xml.Linq.XElement> Descendants(System.Xml.Linq.XName name)
  - [Method] System.Xml.Linq.XElement Element(System.Xml.Linq.XName name)
  - [Method] System.Collections.Generic.IEnumerable`1<System.Xml.Linq.XElement> Elements()
  - [Method] System.Collections.Generic.IEnumerable`1<System.Xml.Linq.XElement> Elements(System.Xml.Linq.XName name)
  - [Method] System.Void RemoveNodes()
  - [Method] System.Void ReplaceNodes(System.Object content)
  - [Method] System.Void ReplaceNodes(System.Object[] content)

class System.Xml.Linq.XDeclaration  [System.Xml.Linq.dll | kept 6/9, stripped 3]
  - [PropertyAccessor] System.Void set_Encoding(System.String value)
  - [PropertyAccessor] System.Void set_Standalone(System.String value)
  - [PropertyAccessor] System.Void set_Version(System.String value)

class System.Xml.Linq.XDocument  [System.Xml.Linq.dll | kept 7/27, stripped 20]
  - [Ctor] .ctor(System.Object[] content)
  - [Ctor] .ctor(System.Xml.Linq.XDeclaration declaration, System.Object[] content)
  - [PropertyAccessor] System.Xml.Linq.XDocumentType get_DocumentType()
  - [Method] static System.Xml.Linq.XDocument Load(System.IO.Stream stream)
  - [Method] static System.Xml.Linq.XDocument Load(System.IO.Stream stream, System.Xml.Linq.LoadOptions options)
  - [Method] static System.Xml.Linq.XDocument Load(System.IO.TextReader textReader)
  - [Method] static System.Xml.Linq.XDocument Load(System.IO.TextReader textReader, System.Xml.Linq.LoadOptions options)
  - [Method] static System.Xml.Linq.XDocument Load(System.String uri)
  - [Method] static System.Xml.Linq.XDocument Load(System.String uri, System.Xml.Linq.LoadOptions options)
  - [Method] static System.Xml.Linq.XDocument Load(System.Xml.XmlReader reader)
  - [Method] static System.Xml.Linq.XDocument Load(System.Xml.XmlReader reader, System.Xml.Linq.LoadOptions options)
  - [Method] static System.Xml.Linq.XDocument Parse(System.String text)
  - [Method] static System.Xml.Linq.XDocument Parse(System.String text, System.Xml.Linq.LoadOptions options)
  - [Method] System.Void Save(System.IO.Stream stream)
  - [Method] System.Void Save(System.IO.Stream stream, System.Xml.Linq.SaveOptions options)
  - [Method] System.Void Save(System.IO.TextWriter textWriter)
  - [Method] System.Void Save(System.IO.TextWriter textWriter, System.Xml.Linq.SaveOptions options)
  - [Method] System.Void Save(System.String fileName)
  - [Method] System.Void Save(System.String fileName, System.Xml.Linq.SaveOptions options)
  - [Method] System.Void Save(System.Xml.XmlWriter writer)

class System.Xml.Linq.XDocumentType  [System.Xml.Linq.dll | kept 8/12, stripped 4]
  - [PropertyAccessor] System.Void set_InternalSubset(System.String value)
  - [PropertyAccessor] System.Void set_Name(System.String value)
  - [PropertyAccessor] System.Void set_PublicId(System.String value)
  - [PropertyAccessor] System.Void set_SystemId(System.String value)

class System.Xml.Linq.XElement  [System.Xml.Linq.dll | kept 12/79, stripped 67]
  - [Ctor] .ctor(System.Xml.Linq.XName name, System.Object content)
  - [Ctor] .ctor(System.Xml.Linq.XName name, System.Object[] content)
  - [PropertyAccessor] static System.Collections.Generic.IEnumerable`1<System.Xml.Linq.XElement> get_EmptySequence()
  - [PropertyAccessor] System.Xml.Linq.XAttribute get_FirstAttribute()
  - [PropertyAccessor] System.Boolean get_HasElements()
  - [PropertyAccessor] System.Xml.Linq.XAttribute get_LastAttribute()
  - [PropertyAccessor] System.Void set_Name(System.Xml.Linq.XName value)
  - [PropertyAccessor] System.Void set_Value(System.String value)
  - [Method] System.Collections.Generic.IEnumerable`1<System.Xml.Linq.XElement> AncestorsAndSelf()
  - [Method] System.Collections.Generic.IEnumerable`1<System.Xml.Linq.XElement> AncestorsAndSelf(System.Xml.Linq.XName name)
  - [Method] System.Collections.Generic.IEnumerable`1<System.Xml.Linq.XAttribute> Attributes(System.Xml.Linq.XName name)
  - [Method] System.Collections.Generic.IEnumerable`1<System.Xml.Linq.XNode> DescendantNodesAndSelf()
  - [Method] System.Collections.Generic.IEnumerable`1<System.Xml.Linq.XElement> DescendantsAndSelf()
  - [Method] System.Collections.Generic.IEnumerable`1<System.Xml.Linq.XElement> DescendantsAndSelf(System.Xml.Linq.XName name)
  - [Method] System.Xml.Linq.XNamespace GetDefaultNamespace()
  - [Method] System.Xml.Linq.XNamespace GetNamespaceOfPrefix(System.String prefix)
  - [Method] static System.Xml.Linq.XElement Load(System.IO.Stream stream)
  - [Method] static System.Xml.Linq.XElement Load(System.IO.Stream stream, System.Xml.Linq.LoadOptions options)
  - [Method] static System.Xml.Linq.XElement Load(System.IO.TextReader textReader)
  - [Method] static System.Xml.Linq.XElement Load(System.IO.TextReader textReader, System.Xml.Linq.LoadOptions options)
  - [Method] static System.Xml.Linq.XElement Load(System.String uri)
  - [Method] static System.Xml.Linq.XElement Load(System.String uri, System.Xml.Linq.LoadOptions options)
  - [Method] static System.Xml.Linq.XElement Load(System.Xml.XmlReader reader)
  - [Method] static System.Xml.Linq.XElement Load(System.Xml.XmlReader reader, System.Xml.Linq.LoadOptions options)
  - [Method] static System.Boolean op_Explicit(System.Xml.Linq.XElement element)
  - [Method] static System.DateTime op_Explicit(System.Xml.Linq.XElement element)
  - [Method] static System.DateTimeOffset op_Explicit(System.Xml.Linq.XElement element)
  - [Method] static System.Decimal op_Explicit(System.Xml.Linq.XElement element)
  - [Method] static System.Double op_Explicit(System.Xml.Linq.XElement element)
  - [Method] static System.Guid op_Explicit(System.Xml.Linq.XElement element)
  - [Method] static System.Int32 op_Explicit(System.Xml.Linq.XElement element)
  - [Method] static System.Int64 op_Explicit(System.Xml.Linq.XElement element)
  - [Method] static System.Nullable`1<System.Boolean> op_Explicit(System.Xml.Linq.XElement element)
  - [Method] static System.Nullable`1<System.DateTime> op_Explicit(System.Xml.Linq.XElement element)
  - [Method] static System.Nullable`1<System.DateTimeOffset> op_Explicit(System.Xml.Linq.XElement element)
  - [Method] static System.Nullable`1<System.Decimal> op_Explicit(System.Xml.Linq.XElement element)
  - [Method] static System.Nullable`1<System.Double> op_Explicit(System.Xml.Linq.XElement element)
  - [Method] static System.Nullable`1<System.Guid> op_Explicit(System.Xml.Linq.XElement element)
  - [Method] static System.Nullable`1<System.Int32> op_Explicit(System.Xml.Linq.XElement element)
  - [Method] static System.Nullable`1<System.Int64> op_Explicit(System.Xml.Linq.XElement element)
  - [Method] static System.Nullable`1<System.Single> op_Explicit(System.Xml.Linq.XElement element)
  - [Method] static System.Nullable`1<System.TimeSpan> op_Explicit(System.Xml.Linq.XElement element)
  - [Method] static System.Nullable`1<System.UInt32> op_Explicit(System.Xml.Linq.XElement element)
  - [Method] static System.Nullable`1<System.UInt64> op_Explicit(System.Xml.Linq.XElement element)
  - [Method] static System.Single op_Explicit(System.Xml.Linq.XElement element)
  - [Method] static System.String op_Explicit(System.Xml.Linq.XElement element)
  - [Method] static System.TimeSpan op_Explicit(System.Xml.Linq.XElement element)
  - [Method] static System.UInt32 op_Explicit(System.Xml.Linq.XElement element)
  - [Method] static System.UInt64 op_Explicit(System.Xml.Linq.XElement element)
  - [Method] static System.Xml.Linq.XElement Parse(System.String text)
  - [Method] static System.Xml.Linq.XElement Parse(System.String text, System.Xml.Linq.LoadOptions options)
  - [Method] System.Void RemoveAll()
  - [Method] System.Void RemoveAttributes()
  - [Method] System.Void ReplaceAll(System.Object content)
  - [Method] System.Void ReplaceAll(System.Object[] content)
  - [Method] System.Void ReplaceAttributes(System.Object content)
  - [Method] System.Void ReplaceAttributes(System.Object[] content)
  - [Method] System.Void Save(System.IO.Stream stream)
  - [Method] System.Void Save(System.IO.Stream stream, System.Xml.Linq.SaveOptions options)
  - [Method] System.Void Save(System.IO.TextWriter textWriter)
  - [Method] System.Void Save(System.IO.TextWriter textWriter, System.Xml.Linq.SaveOptions options)
  - [Method] System.Void Save(System.String fileName)
  - [Method] System.Void Save(System.String fileName, System.Xml.Linq.SaveOptions options)
  - [Method] System.Void Save(System.Xml.XmlWriter writer)
  - [Method] System.Void SetAttributeValue(System.Xml.Linq.XName name, System.Object value)
  - [Method] System.Void SetElementValue(System.Xml.Linq.XName name, System.Object value)
  - [Method] System.Void SetValue(System.Object value)

class System.Xml.Linq.XName  [System.Xml.Linq.dll | kept 10/11, stripped 1]
  - [Method] static System.Boolean op_Inequality(System.Xml.Linq.XName left, System.Xml.Linq.XName right)

class System.Xml.Linq.XNamespace  [System.Xml.Linq.dll | kept 12/13, stripped 1]
  - [Method] static System.Xml.Linq.XName op_Addition(System.Xml.Linq.XNamespace ns, System.String localName)

class System.Xml.Linq.XNode  [System.Xml.Linq.dll | kept 3/29, stripped 26]
  - [PropertyAccessor] static System.Xml.Linq.XNodeDocumentOrderComparer get_DocumentOrderComparer()
  - [PropertyAccessor] static System.Xml.Linq.XNodeEqualityComparer get_EqualityComparer()
  - [PropertyAccessor] System.Xml.Linq.XNode get_NextNode()
  - [PropertyAccessor] System.Xml.Linq.XNode get_PreviousNode()
  - [Method] System.Void AddAfterSelf(System.Object content)
  - [Method] System.Void AddAfterSelf(System.Object[] content)
  - [Method] System.Void AddBeforeSelf(System.Object content)
  - [Method] System.Void AddBeforeSelf(System.Object[] content)
  - [Method] System.Collections.Generic.IEnumerable`1<System.Xml.Linq.XElement> Ancestors()
  - [Method] System.Collections.Generic.IEnumerable`1<System.Xml.Linq.XElement> Ancestors(System.Xml.Linq.XName name)
  - [Method] static System.Int32 CompareDocumentOrder(System.Xml.Linq.XNode n1, System.Xml.Linq.XNode n2)
  - [Method] System.Xml.XmlReader CreateReader()
  - [Method] System.Xml.XmlReader CreateReader(System.Xml.Linq.ReaderOptions readerOptions)
  - [Method] static System.Boolean DeepEquals(System.Xml.Linq.XNode n1, System.Xml.Linq.XNode n2)
  - [Method] System.Collections.Generic.IEnumerable`1<System.Xml.Linq.XElement> ElementsAfterSelf()
  - [Method] System.Collections.Generic.IEnumerable`1<System.Xml.Linq.XElement> ElementsAfterSelf(System.Xml.Linq.XName name)
  - [Method] System.Collections.Generic.IEnumerable`1<System.Xml.Linq.XElement> ElementsBeforeSelf()
  - [Method] System.Collections.Generic.IEnumerable`1<System.Xml.Linq.XElement> ElementsBeforeSelf(System.Xml.Linq.XName name)
  - [Method] System.Boolean IsAfter(System.Xml.Linq.XNode node)
  - [Method] System.Boolean IsBefore(System.Xml.Linq.XNode node)
  - [Method] System.Collections.Generic.IEnumerable`1<System.Xml.Linq.XNode> NodesAfterSelf()
  - [Method] System.Collections.Generic.IEnumerable`1<System.Xml.Linq.XNode> NodesBeforeSelf()
  - [Method] static System.Xml.Linq.XNode ReadFrom(System.Xml.XmlReader reader)
  - [Method] System.Void ReplaceWith(System.Object content)
  - [Method] System.Void ReplaceWith(System.Object[] content)
  - [Method] System.String ToString(System.Xml.Linq.SaveOptions options)

class System.Xml.Linq.XObject  [System.Xml.Linq.dll | kept 5/15, stripped 10]
  - [PropertyAccessor] System.Xml.Linq.XDocument get_Document()
  - [EventAccessor] System.Void add_Changed(System.EventHandler`1<System.Xml.Linq.XObjectChangeEventArgs> value)
  - [EventAccessor] System.Void remove_Changed(System.EventHandler`1<System.Xml.Linq.XObjectChangeEventArgs> value)
  - [EventAccessor] System.Void add_Changing(System.EventHandler`1<System.Xml.Linq.XObjectChangeEventArgs> value)
  - [EventAccessor] System.Void remove_Changing(System.EventHandler`1<System.Xml.Linq.XObjectChangeEventArgs> value)
  - [Method] System.Object Annotation(System.Type type)
  - [Method] System.Collections.Generic.IEnumerable`1<System.Object> Annotations(System.Type type)
  - [Method] System.Collections.Generic.IEnumerable`1<!!0> Annotations<T>()
  - [Method] System.Void RemoveAnnotations(System.Type type)
  - [Method] System.Void RemoveAnnotations<T>()

class System.Xml.Linq.XObjectChangeEventArgs  [System.Xml.Linq.dll | kept 5/6, stripped 1]
  - [PropertyAccessor] System.Xml.Linq.XObjectChange get_ObjectChange()

class System.Xml.Linq.XProcessingInstruction  [System.Xml.Linq.dll | kept 6/8, stripped 2]
  - [PropertyAccessor] System.Void set_Data(System.String value)
  - [PropertyAccessor] System.Void set_Target(System.String value)

class System.Xml.Linq.XStreamingElement  [System.Xml.Linq.dll | kept 1/17, stripped 16]
  - [Ctor] .ctor(System.Xml.Linq.XName name)
  - [Ctor] .ctor(System.Xml.Linq.XName name, System.Object content)
  - [Ctor] .ctor(System.Xml.Linq.XName name, System.Object[] content)
  - [PropertyAccessor] System.Xml.Linq.XName get_Name()
  - [PropertyAccessor] System.Void set_Name(System.Xml.Linq.XName value)
  - [Method] System.Void Add(System.Object content)
  - [Method] System.Void Add(System.Object[] content)
  - [Method] System.Void Save(System.IO.Stream stream)
  - [Method] System.Void Save(System.IO.Stream stream, System.Xml.Linq.SaveOptions options)
  - [Method] System.Void Save(System.IO.TextWriter textWriter)
  - [Method] System.Void Save(System.IO.TextWriter textWriter, System.Xml.Linq.SaveOptions options)
  - [Method] System.Void Save(System.String fileName)
  - [Method] System.Void Save(System.String fileName, System.Xml.Linq.SaveOptions options)
  - [Method] System.Void Save(System.Xml.XmlWriter writer)
  - [Method] System.String ToString(System.Xml.Linq.SaveOptions options)
  - [Method] System.Void WriteTo(System.Xml.XmlWriter writer)

```

### `System.Xml.Schema`（28 个类型）

```text
class System.Xml.Schema.ValidationEventArgs  [System.Xml.dll | kept 2/3, stripped 1]
  - [PropertyAccessor] System.String get_Message()

delegate System.Xml.Schema.ValidationEventHandler  [System.Xml.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object sender, System.Xml.Schema.ValidationEventArgs e, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.Xml.Schema.XmlAtomicValue  [System.Xml.dll | kept 11/13, stripped 2]
  - [PropertyAccessor] System.Boolean get_IsNode()
  - [Method] System.Xml.Schema.XmlAtomicValue Clone()

class System.Xml.Schema.XmlSchema  [System.Xml.dll | kept 24/39, stripped 15]
  - [PropertyAccessor] System.Boolean get_IsCompiled()
  - [PropertyAccessor] System.Xml.XmlAttribute[] get_UnhandledAttributes()
  - [PropertyAccessor] System.Void set_UnhandledAttributes(System.Xml.XmlAttribute[] value)
  - [Method] System.Void Compile(System.Xml.Schema.ValidationEventHandler validationEventHandler)
  - [Method] System.Void Compile(System.Xml.Schema.ValidationEventHandler validationEventHandler, System.Xml.XmlResolver resolver)
  - [Method] static System.Xml.Schema.XmlSchema Read(System.IO.Stream stream, System.Xml.Schema.ValidationEventHandler validationEventHandler)
  - [Method] static System.Xml.Schema.XmlSchema Read(System.IO.TextReader reader, System.Xml.Schema.ValidationEventHandler validationEventHandler)
  - [Method] System.Void Write(System.IO.Stream stream)
  - [Method] System.Void Write(System.IO.Stream stream, System.Xml.XmlNamespaceManager namespaceManager)
  - [Method] System.Void Write(System.IO.TextWriter writer)
  - [Method] System.Void Write(System.IO.TextWriter writer, System.Xml.XmlNamespaceManager namespaceManager)
  - [Method] System.Void Write(System.Xml.XmlWriter writer)
  - [Method] System.Void Write(System.Xml.XmlWriter writer, System.Xml.XmlNamespaceManager namespaceManager)
  - [ConstField] const System.String InstanceNamespace
  - [ConstField] const System.String Namespace

class System.Xml.Schema.XmlSchemaAnnotation  [System.Xml.dll | kept 4/6, stripped 2]
  - [PropertyAccessor] System.Xml.XmlAttribute[] get_UnhandledAttributes()
  - [PropertyAccessor] System.Void set_UnhandledAttributes(System.Xml.XmlAttribute[] value)

class System.Xml.Schema.XmlSchemaAny  [System.Xml.dll | kept 4/5, stripped 1]
  - [PropertyAccessor] System.Xml.Schema.XmlSchemaContentProcessing get_ProcessContents()

class System.Xml.Schema.XmlSchemaAnyAttribute  [System.Xml.dll | kept 4/5, stripped 1]
  - [PropertyAccessor] System.String get_Namespace()

class System.Xml.Schema.XmlSchemaAppInfo  [System.Xml.dll | kept 4/5, stripped 1]
  - [PropertyAccessor] System.String get_Source()

class System.Xml.Schema.XmlSchemaAttribute  [System.Xml.dll | kept 19/20, stripped 1]
  - [PropertyAccessor] System.Object get_AttributeType()

class System.Xml.Schema.XmlSchemaCollection  [System.Xml.dll | kept 5/17, stripped 12]
  - [Ctor] .ctor()
  - [EventAccessor] System.Void add_ValidationEventHandler(System.Xml.Schema.ValidationEventHandler value)
  - [EventAccessor] System.Void remove_ValidationEventHandler(System.Xml.Schema.ValidationEventHandler value)
  - [Method] System.Xml.Schema.XmlSchema Add(System.String ns, System.String uri)
  - [Method] System.Xml.Schema.XmlSchema Add(System.String ns, System.Xml.XmlReader reader)
  - [Method] System.Xml.Schema.XmlSchema Add(System.String ns, System.Xml.XmlReader reader, System.Xml.XmlResolver resolver)
  - [Method] System.Xml.Schema.XmlSchema Add(System.Xml.Schema.XmlSchema schema)
  - [Method] System.Xml.Schema.XmlSchema Add(System.Xml.Schema.XmlSchema schema, System.Xml.XmlResolver resolver)
  - [Method] System.Void Add(System.Xml.Schema.XmlSchemaCollection schema)
  - [Method] System.Boolean Contains(System.String ns)
  - [Method] System.Boolean Contains(System.Xml.Schema.XmlSchema schema)
  - [Method] System.Void CopyTo(System.Xml.Schema.XmlSchema[] array, System.Int32 index)

class System.Xml.Schema.XmlSchemaCompilationSettings  [System.Xml.dll | kept 2/3, stripped 1]
  - [PropertyAccessor] System.Void set_EnableUpaCheck(System.Boolean value)

class System.Xml.Schema.XmlSchemaDatatype  [System.Xml.dll | kept 7/9, stripped 2]
  - [Method] System.Object ChangeType(System.Object value, System.Type targetType)
  - [Method] System.Object ChangeType(System.Object value, System.Type targetType, System.Xml.IXmlNamespaceResolver namespaceResolver)

class System.Xml.Schema.XmlSchemaDocumentation  [System.Xml.dll | kept 4/7, stripped 3]
  - [PropertyAccessor] System.String get_Language()
  - [PropertyAccessor] System.Xml.XmlNode[] get_Markup()
  - [PropertyAccessor] System.String get_Source()

class System.Xml.Schema.XmlSchemaElement  [System.Xml.dll | kept 30/31, stripped 1]
  - [PropertyAccessor] System.Object get_ElementType()

class System.Xml.Schema.XmlSchemaExternal  [System.Xml.dll | kept 7/9, stripped 2]
  - [PropertyAccessor] System.Xml.XmlAttribute[] get_UnhandledAttributes()
  - [PropertyAccessor] System.Void set_UnhandledAttributes(System.Xml.XmlAttribute[] value)

class System.Xml.Schema.XmlSchemaImport  [System.Xml.dll | kept 3/5, stripped 2]
  - [PropertyAccessor] System.Xml.Schema.XmlSchemaAnnotation get_Annotation()
  - [PropertyAccessor] System.Void set_Annotation(System.Xml.Schema.XmlSchemaAnnotation value)

class System.Xml.Schema.XmlSchemaInclude  [System.Xml.dll | kept 1/3, stripped 2]
  - [PropertyAccessor] System.Xml.Schema.XmlSchemaAnnotation get_Annotation()
  - [PropertyAccessor] System.Void set_Annotation(System.Xml.Schema.XmlSchemaAnnotation value)

class System.Xml.Schema.XmlSchemaInference  [System.Xml.dll | kept 5/7, stripped 2]
  - [PropertyAccessor] System.Xml.Schema.XmlSchemaInference+InferenceOption get_TypeInference()
  - [Method] System.Xml.Schema.XmlSchemaSet InferSchema(System.Xml.XmlReader instanceDocument, System.Xml.Schema.XmlSchemaSet schemas)

class System.Xml.Schema.XmlSchemaInferenceException  [System.Xml.dll | kept 3/6, stripped 3]
  - [Ctor] .ctor(System.String message)
  - [Ctor] .ctor(System.String message, System.Exception innerException)
  - [Ctor] .ctor(System.String message, System.Exception innerException, System.Int32 lineNumber, System.Int32 linePosition)

class System.Xml.Schema.XmlSchemaInfo  [System.Xml.dll | kept 16/17, stripped 1]
  - [PropertyAccessor] System.Void set_ContentType(System.Xml.Schema.XmlSchemaContentType value)

class System.Xml.Schema.XmlSchemaObjectCollection  [System.Xml.dll | kept 11/15, stripped 4]
  - [Ctor] .ctor(System.Xml.Schema.XmlSchemaObject parent)
  - [Method] System.Boolean Contains(System.Xml.Schema.XmlSchemaObject item)
  - [Method] System.Void CopyTo(System.Xml.Schema.XmlSchemaObject[] array, System.Int32 index)
  - [Method] System.Int32 IndexOf(System.Xml.Schema.XmlSchemaObject item)

class System.Xml.Schema.XmlSchemaObjectEnumerator  [System.Xml.dll | kept 2/3, stripped 1]
  - [Method] System.Void Reset()

class System.Xml.Schema.XmlSchemaObjectTable  [System.Xml.dll | kept 5/6, stripped 1]
  - [PropertyAccessor] System.Collections.ICollection get_Names()

class System.Xml.Schema.XmlSchemaSet  [System.Xml.dll | kept 21/26, stripped 5]
  - [PropertyAccessor] System.Xml.XmlNameTable get_NameTable()
  - [Method] System.Xml.Schema.XmlSchema Add(System.String targetNamespace, System.String schemaUri)
  - [Method] System.Xml.Schema.XmlSchema Add(System.String targetNamespace, System.Xml.XmlReader schemaDocument)
  - [Method] System.Boolean Contains(System.Xml.Schema.XmlSchema schema)
  - [Method] System.Xml.Schema.XmlSchema Remove(System.Xml.Schema.XmlSchema schema)

class System.Xml.Schema.XmlSchemaType  [System.Xml.dll | kept 17/19, stripped 2]
  - [PropertyAccessor] System.Object get_BaseSchemaType()
  - [Method] static System.Xml.Schema.XmlSchemaComplexType GetBuiltInComplexType(System.Xml.Schema.XmlTypeCode typeCode)

class System.Xml.Schema.XmlSchemaValidationException  [System.Xml.dll | kept 3/8, stripped 5]
  - [Ctor] .ctor(System.String message)
  - [Ctor] .ctor(System.String message, System.Exception innerException)
  - [Ctor] .ctor(System.String message, System.Exception innerException, System.Int32 lineNumber, System.Int32 linePosition)
  - [PropertyAccessor] System.Object get_SourceObject()
  - [Method] System.Void SetSourceObject(System.Object sourceObject)

class System.Xml.Schema.XmlSchemaValidator  [System.Xml.dll | kept 18/29, stripped 11]
  - [PropertyAccessor] System.Xml.IXmlLineInfo get_LineInfoProvider()
  - [PropertyAccessor] System.Uri get_SourceUri()
  - [PropertyAccessor] System.Object get_ValidationEventSender()
  - [Method] System.Xml.Schema.XmlSchemaAttribute[] GetExpectedAttributes()
  - [Method] System.Xml.Schema.XmlSchemaParticle[] GetExpectedParticles()
  - [Method] System.Void GetUnspecifiedDefaultAttributes(System.Collections.ArrayList defaultAttributes)
  - [Method] System.Object ValidateAttribute(System.String localName, System.String namespaceUri, System.String attributeValue, System.Xml.Schema.XmlSchemaInfo schemaInfo)
  - [Method] System.Void ValidateElement(System.String localName, System.String namespaceUri, System.Xml.Schema.XmlSchemaInfo schemaInfo)
  - [Method] System.Object ValidateEndElement(System.Xml.Schema.XmlSchemaInfo schemaInfo, System.Object typedValue)
  - [Method] System.Void ValidateText(System.String elementValue)
  - [Method] System.Void ValidateWhitespace(System.String elementValue)

delegate System.Xml.Schema.XmlValueGetter  [System.Xml.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.AsyncCallback callback, System.Object object)
  - [Method] System.Object EndInvoke(System.IAsyncResult result)

```

### `System.Xml.Serialization`（41 个类型）

```text
class System.Xml.Serialization.CodeIdentifier  [System.Xml.dll | kept 2/4, stripped 2]
  - [Ctor] .ctor()
  - [Method] static System.String MakeCamel(System.String identifier)

interface System.Xml.Serialization.IXmlTextParser  [System.Xml.dll | kept 2/4, stripped 2]
  - [PropertyAccessor] System.Xml.WhitespaceHandling get_WhitespaceHandling()
  - [PropertyAccessor] System.Void set_WhitespaceHandling(System.Xml.WhitespaceHandling value)

class System.Xml.Serialization.UnreferencedObjectEventArgs  [System.Xml.dll | kept 1/3, stripped 2]
  - [PropertyAccessor] System.String get_UnreferencedId()
  - [PropertyAccessor] System.Object get_UnreferencedObject()

delegate System.Xml.Serialization.UnreferencedObjectEventHandler  [System.Xml.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object sender, System.Xml.Serialization.UnreferencedObjectEventArgs e, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.Xml.Serialization.XmlAnyElementAttribute  [System.Xml.dll | kept 4/9, stripped 5]
  - [Ctor] .ctor(System.String name)
  - [Ctor] .ctor(System.String name, System.String ns)
  - [PropertyAccessor] System.Void set_Name(System.String value)
  - [PropertyAccessor] System.Void set_Namespace(System.String value)
  - [PropertyAccessor] System.Void set_Order(System.Int32 value)

class System.Xml.Serialization.XmlAnyElementAttributes  [System.Xml.dll | kept 3/9, stripped 6]
  - [PropertyAccessor] System.Void set_Item(System.Int32 index, System.Xml.Serialization.XmlAnyElementAttribute value)
  - [Method] System.Boolean Contains(System.Xml.Serialization.XmlAnyElementAttribute attribute)
  - [Method] System.Void CopyTo(System.Xml.Serialization.XmlAnyElementAttribute[] array, System.Int32 index)
  - [Method] System.Int32 IndexOf(System.Xml.Serialization.XmlAnyElementAttribute attribute)
  - [Method] System.Void Insert(System.Int32 index, System.Xml.Serialization.XmlAnyElementAttribute attribute)
  - [Method] System.Void Remove(System.Xml.Serialization.XmlAnyElementAttribute attribute)

class System.Xml.Serialization.XmlArrayAttribute  [System.Xml.dll | kept 5/12, stripped 7]
  - [Ctor] .ctor()
  - [Ctor] .ctor(System.String elementName)
  - [PropertyAccessor] System.Void set_ElementName(System.String value)
  - [PropertyAccessor] System.Void set_Form(System.Xml.Schema.XmlSchemaForm value)
  - [PropertyAccessor] System.Void set_IsNullable(System.Boolean value)
  - [PropertyAccessor] System.Void set_Namespace(System.String value)
  - [PropertyAccessor] System.Void set_Order(System.Int32 value)

class System.Xml.Serialization.XmlArrayItemAttribute  [System.Xml.dll | kept 7/18, stripped 11]
  - [Ctor] .ctor()
  - [Ctor] .ctor(System.String elementName)
  - [Ctor] .ctor(System.String elementName, System.Type type)
  - [Ctor] .ctor(System.Type type)
  - [PropertyAccessor] System.Void set_DataType(System.String value)
  - [PropertyAccessor] System.Void set_ElementName(System.String value)
  - [PropertyAccessor] System.Void set_Form(System.Xml.Schema.XmlSchemaForm value)
  - [PropertyAccessor] System.Void set_IsNullable(System.Boolean value)
  - [PropertyAccessor] System.Void set_Namespace(System.String value)
  - [PropertyAccessor] System.Void set_NestingLevel(System.Int32 value)
  - [PropertyAccessor] System.Void set_Type(System.Type value)

class System.Xml.Serialization.XmlArrayItemAttributes  [System.Xml.dll | kept 3/9, stripped 6]
  - [PropertyAccessor] System.Void set_Item(System.Int32 index, System.Xml.Serialization.XmlArrayItemAttribute value)
  - [Method] System.Boolean Contains(System.Xml.Serialization.XmlArrayItemAttribute attribute)
  - [Method] System.Void CopyTo(System.Xml.Serialization.XmlArrayItemAttribute[] array, System.Int32 index)
  - [Method] System.Int32 IndexOf(System.Xml.Serialization.XmlArrayItemAttribute attribute)
  - [Method] System.Void Insert(System.Int32 index, System.Xml.Serialization.XmlArrayItemAttribute attribute)
  - [Method] System.Void Remove(System.Xml.Serialization.XmlArrayItemAttribute attribute)

class System.Xml.Serialization.XmlAttributeAttribute  [System.Xml.dll | kept 6/14, stripped 8]
  - [Ctor] .ctor()
  - [Ctor] .ctor(System.String attributeName, System.Type type)
  - [Ctor] .ctor(System.Type type)
  - [PropertyAccessor] System.Void set_AttributeName(System.String value)
  - [PropertyAccessor] System.Void set_Form(System.Xml.Schema.XmlSchemaForm value)
  - [PropertyAccessor] System.Void set_Namespace(System.String value)
  - [PropertyAccessor] System.Type get_Type()
  - [PropertyAccessor] System.Void set_Type(System.Type value)

class System.Xml.Serialization.XmlAttributeEventArgs  [System.Xml.dll | kept 0/5, stripped 5]
  - [PropertyAccessor] System.Xml.XmlAttribute get_Attr()
  - [PropertyAccessor] System.String get_ExpectedAttributes()
  - [PropertyAccessor] System.Int32 get_LineNumber()
  - [PropertyAccessor] System.Int32 get_LinePosition()
  - [PropertyAccessor] System.Object get_ObjectBeingDeserialized()

delegate System.Xml.Serialization.XmlAttributeEventHandler  [System.Xml.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object sender, System.Xml.Serialization.XmlAttributeEventArgs e, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.Xml.Serialization.XmlAttributeOverrides  [System.Xml.dll | kept 3/5, stripped 2]
  - [Method] System.Void Add(System.Type type, System.String member, System.Xml.Serialization.XmlAttributes attributes)
  - [Method] System.Void Add(System.Type type, System.Xml.Serialization.XmlAttributes attributes)

class System.Xml.Serialization.XmlAttributes  [System.Xml.dll | kept 15/26, stripped 11]
  - [PropertyAccessor] System.Void set_XmlAnyAttribute(System.Xml.Serialization.XmlAnyAttributeAttribute value)
  - [PropertyAccessor] System.Void set_XmlArray(System.Xml.Serialization.XmlArrayAttribute value)
  - [PropertyAccessor] System.Void set_XmlAttribute(System.Xml.Serialization.XmlAttributeAttribute value)
  - [PropertyAccessor] System.Void set_XmlDefaultValue(System.Object value)
  - [PropertyAccessor] System.Xml.Serialization.XmlEnumAttribute get_XmlEnum()
  - [PropertyAccessor] System.Void set_XmlEnum(System.Xml.Serialization.XmlEnumAttribute value)
  - [PropertyAccessor] System.Void set_XmlIgnore(System.Boolean value)
  - [PropertyAccessor] System.Void set_Xmlns(System.Boolean value)
  - [PropertyAccessor] System.Void set_XmlRoot(System.Xml.Serialization.XmlRootAttribute value)
  - [PropertyAccessor] System.Void set_XmlText(System.Xml.Serialization.XmlTextAttribute value)
  - [PropertyAccessor] System.Void set_XmlType(System.Xml.Serialization.XmlTypeAttribute value)

class System.Xml.Serialization.XmlChoiceIdentifierAttribute  [System.Xml.dll | kept 1/4, stripped 3]
  - [Ctor] .ctor()
  - [Ctor] .ctor(System.String name)
  - [PropertyAccessor] System.Void set_MemberName(System.String value)

class System.Xml.Serialization.XmlElementAttribute  [System.Xml.dll | kept 9/18, stripped 9]
  - [Ctor] .ctor()
  - [Ctor] .ctor(System.Type type)
  - [PropertyAccessor] System.Void set_DataType(System.String value)
  - [PropertyAccessor] System.Void set_ElementName(System.String value)
  - [PropertyAccessor] System.Void set_Form(System.Xml.Schema.XmlSchemaForm value)
  - [PropertyAccessor] System.Void set_IsNullable(System.Boolean value)
  - [PropertyAccessor] System.Void set_Namespace(System.String value)
  - [PropertyAccessor] System.Void set_Order(System.Int32 value)
  - [PropertyAccessor] System.Void set_Type(System.Type value)

class System.Xml.Serialization.XmlElementAttributes  [System.Xml.dll | kept 3/9, stripped 6]
  - [PropertyAccessor] System.Void set_Item(System.Int32 index, System.Xml.Serialization.XmlElementAttribute value)
  - [Method] System.Boolean Contains(System.Xml.Serialization.XmlElementAttribute attribute)
  - [Method] System.Void CopyTo(System.Xml.Serialization.XmlElementAttribute[] array, System.Int32 index)
  - [Method] System.Int32 IndexOf(System.Xml.Serialization.XmlElementAttribute attribute)
  - [Method] System.Void Insert(System.Int32 index, System.Xml.Serialization.XmlElementAttribute attribute)
  - [Method] System.Void Remove(System.Xml.Serialization.XmlElementAttribute attribute)

class System.Xml.Serialization.XmlElementEventArgs  [System.Xml.dll | kept 0/5, stripped 5]
  - [PropertyAccessor] System.Xml.XmlElement get_Element()
  - [PropertyAccessor] System.String get_ExpectedElements()
  - [PropertyAccessor] System.Int32 get_LineNumber()
  - [PropertyAccessor] System.Int32 get_LinePosition()
  - [PropertyAccessor] System.Object get_ObjectBeingDeserialized()

delegate System.Xml.Serialization.XmlElementEventHandler  [System.Xml.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object sender, System.Xml.Serialization.XmlElementEventArgs e, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.Xml.Serialization.XmlEnumAttribute  [System.Xml.dll | kept 2/4, stripped 2]
  - [Ctor] .ctor()
  - [PropertyAccessor] System.Void set_Name(System.String value)

class System.Xml.Serialization.XmlIncludeAttribute  [System.Xml.dll | kept 1/3, stripped 2]
  - [Ctor] .ctor(System.Type type)
  - [PropertyAccessor] System.Void set_Type(System.Type value)

class System.Xml.Serialization.XmlMapping  [System.Xml.dll | kept 3/4, stripped 1]
  - [PropertyAccessor] System.String get_XsdElementName()

class System.Xml.Serialization.XmlMemberMapping  [System.Xml.dll | kept 0/9, stripped 9]
  - [PropertyAccessor] System.Boolean get_Any()
  - [PropertyAccessor] System.Boolean get_CheckSpecified()
  - [PropertyAccessor] System.String get_ElementName()
  - [PropertyAccessor] System.String get_MemberName()
  - [PropertyAccessor] System.String get_Namespace()
  - [PropertyAccessor] System.String get_TypeFullName()
  - [PropertyAccessor] System.String get_TypeName()
  - [PropertyAccessor] System.String get_TypeNamespace()
  - [PropertyAccessor] System.String get_XsdElementName()

class System.Xml.Serialization.XmlMembersMapping  [System.Xml.dll | kept 1/4, stripped 3]
  - [PropertyAccessor] System.Xml.Serialization.XmlMemberMapping get_Item(System.Int32 index)
  - [PropertyAccessor] System.String get_TypeName()
  - [PropertyAccessor] System.String get_TypeNamespace()

class System.Xml.Serialization.XmlNodeEventArgs  [System.Xml.dll | kept 0/8, stripped 8]
  - [PropertyAccessor] System.Int32 get_LineNumber()
  - [PropertyAccessor] System.Int32 get_LinePosition()
  - [PropertyAccessor] System.String get_LocalName()
  - [PropertyAccessor] System.String get_Name()
  - [PropertyAccessor] System.String get_NamespaceURI()
  - [PropertyAccessor] System.Xml.XmlNodeType get_NodeType()
  - [PropertyAccessor] System.Object get_ObjectBeingDeserialized()
  - [PropertyAccessor] System.String get_Text()

delegate System.Xml.Serialization.XmlNodeEventHandler  [System.Xml.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object sender, System.Xml.Serialization.XmlNodeEventArgs e, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.Xml.Serialization.XmlReflectionImporter  [System.Xml.dll | kept 5/14, stripped 9]
  - [Ctor] .ctor()
  - [Ctor] .ctor(System.String defaultNamespace)
  - [Ctor] .ctor(System.Xml.Serialization.XmlAttributeOverrides attributeOverrides)
  - [Method] System.Xml.Serialization.XmlMembersMapping ImportMembersMapping(System.String elementName, System.String ns, System.Xml.Serialization.XmlReflectionMember[] members, System.Boolean hasWrapperElement)
  - [Method] System.Xml.Serialization.XmlMembersMapping ImportMembersMapping(System.String elementName, System.String ns, System.Xml.Serialization.XmlReflectionMember[] members, System.Boolean hasWrapperElement, System.Boolean rpc)
  - [Method] System.Xml.Serialization.XmlMembersMapping ImportMembersMapping(System.String elementName, System.String ns, System.Xml.Serialization.XmlReflectionMember[] members, System.Boolean hasWrapperElement, System.Boolean rpc, System.Boolean openModel)
  - [Method] System.Xml.Serialization.XmlMembersMapping ImportMembersMapping(System.String elementName, System.String ns, System.Xml.Serialization.XmlReflectionMember[] members, System.Boolean hasWrapperElement, System.Boolean rpc, System.Boolean openModel, System.Xml.Serialization.XmlMappingAccess access)
  - [Method] System.Xml.Serialization.XmlTypeMapping ImportTypeMapping(System.Type type, System.Xml.Serialization.XmlRootAttribute root)
  - [Method] System.Void IncludeTypes(System.Reflection.ICustomAttributeProvider provider)

class System.Xml.Serialization.XmlReflectionMember  [System.Xml.dll | kept 4/13, stripped 9]
  - [Ctor] .ctor()
  - [PropertyAccessor] System.Void set_IsReturnValue(System.Boolean value)
  - [PropertyAccessor] System.Void set_MemberName(System.String value)
  - [PropertyAccessor] System.Void set_MemberType(System.Type value)
  - [PropertyAccessor] System.Boolean get_OverrideIsNullable()
  - [PropertyAccessor] System.Void set_OverrideIsNullable(System.Boolean value)
  - [PropertyAccessor] System.Xml.Serialization.SoapAttributes get_SoapAttributes()
  - [PropertyAccessor] System.Void set_SoapAttributes(System.Xml.Serialization.SoapAttributes value)
  - [PropertyAccessor] System.Void set_XmlAttributes(System.Xml.Serialization.XmlAttributes value)

delegate System.Xml.Serialization.XmlSerializationCollectionFixupCallback  [System.Xml.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object collection, System.Object collectionItems, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

delegate System.Xml.Serialization.XmlSerializationFixupCallback  [System.Xml.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object fixup, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

delegate System.Xml.Serialization.XmlSerializationReadCallback  [System.Xml.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.AsyncCallback callback, System.Object object)
  - [Method] System.Object EndInvoke(System.IAsyncResult result)

class System.Xml.Serialization.XmlSerializationReader  [System.Xml.dll | kept 41/79, stripped 38]
  - [PropertyAccessor] System.Boolean get_DecodeName()
  - [PropertyAccessor] System.Void set_DecodeName(System.Boolean value)
  - [PropertyAccessor] System.Boolean get_IsReturnValue()
  - [PropertyAccessor] System.Void set_IsReturnValue(System.Boolean value)
  - [PropertyAccessor] System.Int32 get_ReaderCount()
  - [Method] System.Void CheckReaderCount(System.Int32& whileIterations, System.Int32& readerCount)
  - [Method] System.String CollapseWhitespace(System.String value)
  - [Method] System.Exception CreateAbstractTypeException(System.String name, System.String ns)
  - [Method] System.Exception CreateBadDerivationException(System.String xsdDerived, System.String nsDerived, System.String xsdBase, System.String nsBase, System.String clrDerived, System.String clrBase)
  - [Method] System.Exception CreateCtorHasSecurityException(System.String typeName)
  - [Method] System.Exception CreateInaccessibleConstructorException(System.String typeName)
  - [Method] System.Exception CreateInvalidCastException(System.Type type, System.Object value)
  - [Method] System.Exception CreateInvalidCastException(System.Type type, System.Object value, System.String id)
  - [Method] System.Exception CreateMissingIXmlSerializableType(System.String name, System.String ns, System.String clrType)
  - [Method] System.Void FixupArrayRefs(System.Object fixup)
  - [Method] System.Int32 GetArrayLength(System.String name, System.String ns)
  - [Method] System.Boolean ReadReference(System.String& fixupReference)
  - [Method] System.Xml.Serialization.IXmlSerializable ReadSerializable(System.Xml.Serialization.IXmlSerializable serializable, System.Boolean wrappedAny)
  - [Method] System.String ReadString(System.String value)
  - [Method] System.String ReadString(System.String value, System.Boolean trim)
  - [Method] System.Object ReadTypedNull(System.Xml.XmlQualifiedName type)
  - [Method] System.Void Referenced(System.Object o)
  - [Method] static System.Reflection.Assembly ResolveDynamicAssembly(System.String assemblyFullName)
  - [Method] System.Byte[] ToByteArrayBase64(System.Boolean isNull)
  - [Method] static System.Byte[] ToByteArrayBase64(System.String value)
  - [Method] System.Byte[] ToByteArrayHex(System.Boolean isNull)
  - [Method] static System.Byte[] ToByteArrayHex(System.String value)
  - [Method] static System.Char ToChar(System.String value)
  - [Method] static System.DateTime ToDate(System.String value)
  - [Method] static System.DateTime ToDateTime(System.String value)
  - [Method] static System.Int64 ToEnum(System.String value, System.Collections.Hashtable h, System.String typeName)
  - [Method] static System.DateTime ToTime(System.String value)
  - [Method] static System.String ToXmlName(System.String value)
  - [Method] static System.String ToXmlNCName(System.String value)
  - [Method] static System.String ToXmlNmToken(System.String value)
  - [Method] static System.String ToXmlNmTokens(System.String value)
  - [Method] System.Void UnknownAttribute(System.Object o, System.Xml.XmlAttribute attr)
  - [Method] System.Void UnknownElement(System.Object o, System.Xml.XmlElement elem)

delegate System.Xml.Serialization.XmlSerializationWriteCallback  [System.Xml.dll | kept 2/4, stripped 2]
  - [Method] System.IAsyncResult BeginInvoke(System.Object o, System.AsyncCallback callback, System.Object object)
  - [Method] System.Void EndInvoke(System.IAsyncResult result)

class System.Xml.Serialization.XmlSerializationWriter  [System.Xml.dll | kept 40/98, stripped 58]
  - [PropertyAccessor] System.Boolean get_EscapeName()
  - [PropertyAccessor] System.Void set_EscapeName(System.Boolean value)
  - [PropertyAccessor] System.Collections.ArrayList get_Namespaces()
  - [PropertyAccessor] System.Void set_Namespaces(System.Collections.ArrayList value)
  - [PropertyAccessor] System.Void set_Writer(System.Xml.XmlWriter value)
  - [Method] System.Exception CreateChoiceIdentifierValueException(System.String value, System.String identifier, System.String name, System.String ns)
  - [Method] System.Exception CreateInvalidAnyTypeException(System.Object o)
  - [Method] System.Exception CreateInvalidAnyTypeException(System.Type type)
  - [Method] System.Exception CreateInvalidChoiceIdentifierValueException(System.String type, System.String identifier)
  - [Method] System.Exception CreateInvalidEnumValueException(System.Object value, System.String typeName)
  - [Method] System.Exception CreateMismatchChoiceException(System.String value, System.String elementName, System.String enumValue)
  - [Method] static System.Byte[] FromByteArrayBase64(System.Byte[] value)
  - [Method] static System.String FromByteArrayHex(System.Byte[] value)
  - [Method] static System.String FromChar(System.Char value)
  - [Method] static System.String FromDate(System.DateTime value)
  - [Method] static System.String FromDateTime(System.DateTime value)
  - [Method] static System.String FromEnum(System.Int64 value, System.String[] values, System.Int64[] ids)
  - [Method] static System.String FromEnum(System.Int64 value, System.String[] values, System.Int64[] ids, System.String typeName)
  - [Method] static System.String FromTime(System.DateTime value)
  - [Method] static System.String FromXmlName(System.String name)
  - [Method] static System.String FromXmlNCName(System.String ncName)
  - [Method] static System.String FromXmlNmToken(System.String nmToken)
  - [Method] static System.String FromXmlNmTokens(System.String nmTokens)
  - [Method] System.String FromXmlQualifiedName(System.Xml.XmlQualifiedName xmlQualifiedName, System.Boolean ignoreEmpty)
  - [Method] static System.Reflection.Assembly ResolveDynamicAssembly(System.String assemblyFullName)
  - [Method] System.Void WriteAttribute(System.String localName, System.Byte[] value)
  - [Method] System.Void WriteAttribute(System.String localName, System.String value)
  - [Method] System.Void WriteAttribute(System.String localName, System.String ns, System.Byte[] value)
  - [Method] System.Void WriteElementQualifiedName(System.String localName, System.Xml.XmlQualifiedName value)
  - [Method] System.Void WriteElementQualifiedName(System.String localName, System.Xml.XmlQualifiedName value, System.Xml.XmlQualifiedName xsiType)
  - [Method] System.Void WriteElementString(System.String localName, System.String value)
  - [Method] System.Void WriteElementString(System.String localName, System.String value, System.Xml.XmlQualifiedName xsiType)
  - [Method] System.Void WriteElementStringRaw(System.String localName, System.Byte[] value)
  - [Method] System.Void WriteElementStringRaw(System.String localName, System.Byte[] value, System.Xml.XmlQualifiedName xsiType)
  - [Method] System.Void WriteElementStringRaw(System.String localName, System.String value)
  - [Method] System.Void WriteElementStringRaw(System.String localName, System.String ns, System.Byte[] value)
  - [Method] System.Void WriteElementStringRaw(System.String localName, System.String ns, System.Byte[] value, System.Xml.XmlQualifiedName xsiType)
  - [Method] System.Void WriteElementStringRaw(System.String localName, System.String ns, System.String value)
  - [Method] System.Void WriteElementStringRaw(System.String localName, System.String ns, System.String value, System.Xml.XmlQualifiedName xsiType)
  - [Method] System.Void WriteElementStringRaw(System.String localName, System.String value, System.Xml.XmlQualifiedName xsiType)
  - [Method] System.Void WriteEmptyTag(System.String name)
  - [Method] System.Void WriteEmptyTag(System.String name, System.String ns)
  - [Method] System.Void WriteId(System.Object o)
  - [Method] System.Void WriteNullableStringEncodedRaw(System.String name, System.String ns, System.Byte[] value, System.Xml.XmlQualifiedName xsiType)
  - [Method] System.Void WriteNullableStringEncodedRaw(System.String name, System.String ns, System.String value, System.Xml.XmlQualifiedName xsiType)
  - [Method] System.Void WriteNullableStringLiteralRaw(System.String name, System.String ns, System.Byte[] value)
  - [Method] System.Void WriteNullableStringLiteralRaw(System.String name, System.String ns, System.String value)
  - [Method] System.Void WriteNullTagEncoded(System.String name)
  - [Method] System.Void WriteNullTagLiteral(System.String name)
  - [Method] System.Void WritePotentiallyReferencingElement(System.String n, System.String ns, System.Object o)
  - [Method] System.Void WritePotentiallyReferencingElement(System.String n, System.String ns, System.Object o, System.Type ambientType)
  - [Method] System.Void WritePotentiallyReferencingElement(System.String n, System.String ns, System.Object o, System.Type ambientType, System.Boolean suppressReference)
  - [Method] System.Void WriteReferencingElement(System.String n, System.String ns, System.Object o)
  - [Method] System.Void WriteRpcResult(System.String name, System.String ns)
  - [Method] System.Void WriteStartElement(System.String name)
  - [Method] System.Void WriteStartElement(System.String name, System.String ns, System.Object o, System.Boolean writePrefixed, System.Xml.Serialization.XmlSerializerNamespaces xmlns)
  - [Method] System.Void WriteValue(System.Byte[] value)
  - [Method] System.Void WriteXmlAttribute(System.Xml.XmlNode node)

class System.Xml.Serialization.XmlSerializer  [System.Xml.dll | kept 10/41, stripped 31]
  - [Ctor] .ctor()
  - [Ctor] .ctor(System.Type type)
  - [Ctor] .ctor(System.Type type, System.String defaultNamespace)
  - [Ctor] .ctor(System.Type type, System.Type[] extraTypes)
  - [Ctor] .ctor(System.Type type, System.Xml.Serialization.XmlAttributeOverrides overrides)
  - [Ctor] .ctor(System.Type type, System.Xml.Serialization.XmlAttributeOverrides overrides, System.Type[] extraTypes, System.Xml.Serialization.XmlRootAttribute root, System.String defaultNamespace, System.String location)
  - [Ctor] .ctor(System.Type type, System.Xml.Serialization.XmlRootAttribute root)
  - [Ctor] .ctor(System.Xml.Serialization.XmlTypeMapping xmlTypeMapping)
  - [EventAccessor] System.Void add_UnknownAttribute(System.Xml.Serialization.XmlAttributeEventHandler value)
  - [EventAccessor] System.Void remove_UnknownAttribute(System.Xml.Serialization.XmlAttributeEventHandler value)
  - [EventAccessor] System.Void add_UnknownElement(System.Xml.Serialization.XmlElementEventHandler value)
  - [EventAccessor] System.Void remove_UnknownElement(System.Xml.Serialization.XmlElementEventHandler value)
  - [EventAccessor] System.Void add_UnknownNode(System.Xml.Serialization.XmlNodeEventHandler value)
  - [EventAccessor] System.Void remove_UnknownNode(System.Xml.Serialization.XmlNodeEventHandler value)
  - [EventAccessor] System.Void add_UnreferencedObject(System.Xml.Serialization.UnreferencedObjectEventHandler value)
  - [EventAccessor] System.Void remove_UnreferencedObject(System.Xml.Serialization.UnreferencedObjectEventHandler value)
  - [Method] System.Boolean CanDeserialize(System.Xml.XmlReader xmlReader)
  - [Method] System.Object Deserialize(System.IO.Stream stream)
  - [Method] System.Object Deserialize(System.Xml.XmlReader xmlReader, System.String encodingStyle)
  - [Method] System.Object Deserialize(System.Xml.XmlReader xmlReader, System.String encodingStyle, System.Xml.Serialization.XmlDeserializationEvents events)
  - [Method] System.Object Deserialize(System.Xml.XmlReader xmlReader, System.Xml.Serialization.XmlDeserializationEvents events)
  - [Method] static System.Xml.Serialization.XmlSerializer[] FromMappings(System.Xml.Serialization.XmlMapping[] mappings)
  - [Method] static System.Xml.Serialization.XmlSerializer[] FromMappings(System.Xml.Serialization.XmlMapping[] mappings, System.Type type)
  - [Method] static System.Xml.Serialization.XmlSerializer[] FromTypes(System.Type[] types)
  - [Method] static System.String GetXmlSerializerAssemblyName(System.Type type)
  - [Method] static System.String GetXmlSerializerAssemblyName(System.Type type, System.String defaultNamespace)
  - [Method] System.Void Serialize(System.IO.Stream stream, System.Object o)
  - [Method] System.Void Serialize(System.IO.Stream stream, System.Object o, System.Xml.Serialization.XmlSerializerNamespaces namespaces)
  - [Method] System.Void Serialize(System.IO.TextWriter textWriter, System.Object o, System.Xml.Serialization.XmlSerializerNamespaces namespaces)
  - [Method] System.Void Serialize(System.Xml.XmlWriter xmlWriter, System.Object o, System.Xml.Serialization.XmlSerializerNamespaces namespaces, System.String encodingStyle)
  - [Method] System.Void Serialize(System.Xml.XmlWriter xmlWriter, System.Object o, System.Xml.Serialization.XmlSerializerNamespaces namespaces, System.String encodingStyle, System.String id)

class System.Xml.Serialization.XmlSerializerFactory  [System.Xml.dll | kept 4/9, stripped 5]
  - [Method] System.Xml.Serialization.XmlSerializer CreateSerializer(System.Type type, System.String defaultNamespace)
  - [Method] System.Xml.Serialization.XmlSerializer CreateSerializer(System.Type type, System.Type[] extraTypes)
  - [Method] System.Xml.Serialization.XmlSerializer CreateSerializer(System.Type type, System.Xml.Serialization.XmlAttributeOverrides overrides)
  - [Method] System.Xml.Serialization.XmlSerializer CreateSerializer(System.Type type, System.Xml.Serialization.XmlAttributeOverrides overrides, System.Type[] extraTypes, System.Xml.Serialization.XmlRootAttribute root, System.String defaultNamespace, System.String location)
  - [Method] System.Xml.Serialization.XmlSerializer CreateSerializer(System.Xml.Serialization.XmlTypeMapping xmlTypeMapping)

class System.Xml.Serialization.XmlSerializerImplementation  [System.Xml.dll | kept 1/8, stripped 7]
  - [Ctor] .ctor()
  - [PropertyAccessor] System.Xml.Serialization.XmlSerializationReader get_Reader()
  - [PropertyAccessor] System.Collections.Hashtable get_ReadMethods()
  - [PropertyAccessor] System.Collections.Hashtable get_TypedSerializers()
  - [PropertyAccessor] System.Collections.Hashtable get_WriteMethods()
  - [Method] System.Boolean CanSerialize(System.Type type)
  - [Method] System.Xml.Serialization.XmlSerializer GetSerializer(System.Type type)

class System.Xml.Serialization.XmlSerializerNamespaces  [System.Xml.dll | kept 4/6, stripped 2]
  - [Ctor] .ctor(System.Xml.Serialization.XmlSerializerNamespaces namespaces)
  - [Ctor] .ctor(System.Xml.XmlQualifiedName[] namespaces)

class System.Xml.Serialization.XmlTextAttribute  [System.Xml.dll | kept 3/6, stripped 3]
  - [Ctor] .ctor(System.Type type)
  - [PropertyAccessor] System.Void set_DataType(System.String value)
  - [PropertyAccessor] System.Void set_Type(System.Type value)

class System.Xml.Serialization.XmlTypeAttribute  [System.Xml.dll | kept 3/10, stripped 7]
  - [Ctor] .ctor()
  - [Ctor] .ctor(System.String typeName)
  - [PropertyAccessor] System.Boolean get_AnonymousType()
  - [PropertyAccessor] System.Void set_AnonymousType(System.Boolean value)
  - [PropertyAccessor] System.Void set_IncludeInSchema(System.Boolean value)
  - [PropertyAccessor] System.Void set_Namespace(System.String value)
  - [PropertyAccessor] System.Void set_TypeName(System.String value)

class System.Xml.Serialization.XmlTypeMapping  [System.Xml.dll | kept 1/4, stripped 3]
  - [PropertyAccessor] System.String get_TypeName()
  - [PropertyAccessor] System.String get_XsdTypeName()
  - [PropertyAccessor] System.String get_XsdTypeNamespace()

```

### `System.Xml.XPath`（4 个类型）

```text
class System.Xml.XPath.XPathDocument  [System.Xml.dll | kept 0/7, stripped 7]
  - [Ctor] .ctor(System.IO.Stream stream)
  - [Ctor] .ctor(System.IO.TextReader textReader)
  - [Ctor] .ctor(System.String uri)
  - [Ctor] .ctor(System.String uri, System.Xml.XmlSpace space)
  - [Ctor] .ctor(System.Xml.XmlReader reader)
  - [Ctor] .ctor(System.Xml.XmlReader reader, System.Xml.XmlSpace space)
  - [Method] System.Xml.XPath.XPathNavigator CreateNavigator()

class System.Xml.XPath.XPathException  [System.Xml.dll | kept 5/6, stripped 1]
  - [Ctor] .ctor(System.String message)

class System.Xml.XPath.XPathItem  [System.Xml.dll | kept 12/13, stripped 1]
  - [PropertyAccessor] System.Boolean get_IsNode()

class System.Xml.XPath.XPathNavigator  [System.Xml.dll | kept 27/117, stripped 90]
  - [PropertyAccessor] System.String get_BaseURI()
  - [PropertyAccessor] System.Boolean get_CanEdit()
  - [PropertyAccessor] System.Boolean get_HasAttributes()
  - [PropertyAccessor] System.Boolean get_HasChildren()
  - [PropertyAccessor] System.String get_InnerXml()
  - [PropertyAccessor] System.Void set_InnerXml(System.String value)
  - [PropertyAccessor] System.Boolean get_IsEmptyElement()
  - [PropertyAccessor] System.Boolean get_IsNode()
  - [PropertyAccessor] System.String get_Name()
  - [PropertyAccessor] static System.Collections.IEqualityComparer get_NavigatorComparer()
  - [PropertyAccessor] System.String get_OuterXml()
  - [PropertyAccessor] System.Void set_OuterXml(System.String value)
  - [PropertyAccessor] System.String get_XmlLang()
  - [Method] System.Xml.XmlWriter AppendChild()
  - [Method] System.Void AppendChild(System.String newChild)
  - [Method] System.Void AppendChild(System.Xml.XmlReader newChild)
  - [Method] System.Void AppendChild(System.Xml.XPath.XPathNavigator newChild)
  - [Method] System.Void AppendChildElement(System.String prefix, System.String localName, System.String namespaceURI, System.String value)
  - [Method] System.Boolean CheckValidity(System.Xml.Schema.XmlSchemaSet schemas, System.Xml.Schema.ValidationEventHandler validationEventHandler)
  - [Method] System.Xml.XmlNodeOrder ComparePosition(System.Xml.XPath.XPathNavigator nav)
  - [Method] System.Xml.XPath.XPathExpression Compile(System.String xpath)
  - [Method] System.Void CreateAttribute(System.String prefix, System.String localName, System.String namespaceURI, System.String value)
  - [Method] System.Xml.XmlWriter CreateAttributes()
  - [Method] System.Xml.XPath.XPathNavigator CreateNavigator()
  - [Method] System.Void DeleteRange(System.Xml.XPath.XPathNavigator lastSiblingToDelete)
  - [Method] System.Void DeleteSelf()
  - [Method] System.Object Evaluate(System.String xpath)
  - [Method] System.Object Evaluate(System.String xpath, System.Xml.IXmlNamespaceResolver resolver)
  - [Method] System.Object Evaluate(System.Xml.XPath.XPathExpression expr)
  - [Method] System.Object Evaluate(System.Xml.XPath.XPathExpression expr, System.Xml.XPath.XPathNodeIterator context)
  - [Method] System.String GetAttribute(System.String localName, System.String namespaceURI)
  - [Method] System.String GetNamespace(System.String name)
  - [Method] System.Xml.XmlWriter InsertAfter()
  - [Method] System.Void InsertAfter(System.String newSibling)
  - [Method] System.Void InsertAfter(System.Xml.XmlReader newSibling)
  - [Method] System.Void InsertAfter(System.Xml.XPath.XPathNavigator newSibling)
  - [Method] System.Xml.XmlWriter InsertBefore()
  - [Method] System.Void InsertBefore(System.String newSibling)
  - [Method] System.Void InsertBefore(System.Xml.XmlReader newSibling)
  - [Method] System.Void InsertBefore(System.Xml.XPath.XPathNavigator newSibling)
  - [Method] System.Void InsertElementAfter(System.String prefix, System.String localName, System.String namespaceURI, System.String value)
  - [Method] System.Void InsertElementBefore(System.String prefix, System.String localName, System.String namespaceURI, System.String value)
  - [Method] System.Boolean IsDescendant(System.Xml.XPath.XPathNavigator nav)
  - [Method] System.Boolean Matches(System.String xpath)
  - [Method] System.Boolean Matches(System.Xml.XPath.XPathExpression expr)
  - [Method] System.Boolean MoveTo(System.Xml.XPath.XPathNavigator other)
  - [Method] System.Boolean MoveToAttribute(System.String localName, System.String namespaceURI)
  - [Method] System.Boolean MoveToChild(System.String localName, System.String namespaceURI)
  - [Method] System.Boolean MoveToChild(System.Xml.XPath.XPathNodeType type)
  - [Method] System.Boolean MoveToFirst()
  - [Method] System.Boolean MoveToFirstAttribute()
  - [Method] System.Boolean MoveToFirstChild()
  - [Method] System.Boolean MoveToFirstNamespace()
  - [Method] System.Boolean MoveToFollowing(System.String localName, System.String namespaceURI)
  - [Method] System.Boolean MoveToFollowing(System.String localName, System.String namespaceURI, System.Xml.XPath.XPathNavigator end)
  - [Method] System.Boolean MoveToFollowing(System.Xml.XPath.XPathNodeType type)
  - [Method] System.Boolean MoveToFollowing(System.Xml.XPath.XPathNodeType type, System.Xml.XPath.XPathNavigator end)
  - [Method] System.Boolean MoveToId(System.String id)
  - [Method] System.Boolean MoveToNext()
  - [Method] System.Boolean MoveToNext(System.String localName, System.String namespaceURI)
  - [Method] System.Boolean MoveToNext(System.Xml.XPath.XPathNodeType type)
  - [Method] System.Boolean MoveToNextAttribute()
  - [Method] System.Boolean MoveToNextNamespace()
  - [Method] System.Boolean MoveToPrevious()
  - [Method] System.Void MoveToRoot()
  - [Method] System.Xml.XmlWriter PrependChild()
  - [Method] System.Void PrependChild(System.String newChild)
  - [Method] System.Void PrependChild(System.Xml.XmlReader newChild)
  - [Method] System.Void PrependChild(System.Xml.XPath.XPathNavigator newChild)
  - [Method] System.Void PrependChildElement(System.String prefix, System.String localName, System.String namespaceURI, System.String value)
  - [Method] System.Xml.XmlReader ReadSubtree()
  - [Method] System.Xml.XmlWriter ReplaceRange(System.Xml.XPath.XPathNavigator lastSiblingToReplace)
  - [Method] System.Void ReplaceSelf(System.String newNode)
  - [Method] System.Void ReplaceSelf(System.Xml.XmlReader newNode)
  - [Method] System.Void ReplaceSelf(System.Xml.XPath.XPathNavigator newNode)
  - [Method] System.Xml.XPath.XPathNodeIterator Select(System.String xpath)
  - [Method] System.Xml.XPath.XPathNodeIterator Select(System.String xpath, System.Xml.IXmlNamespaceResolver resolver)
  - [Method] System.Xml.XPath.XPathNodeIterator Select(System.Xml.XPath.XPathExpression expr)
  - [Method] System.Xml.XPath.XPathNodeIterator SelectAncestors(System.String name, System.String namespaceURI, System.Boolean matchSelf)
  - [Method] System.Xml.XPath.XPathNodeIterator SelectAncestors(System.Xml.XPath.XPathNodeType type, System.Boolean matchSelf)
  - [Method] System.Xml.XPath.XPathNodeIterator SelectChildren(System.String name, System.String namespaceURI)
  - [Method] System.Xml.XPath.XPathNodeIterator SelectChildren(System.Xml.XPath.XPathNodeType type)
  - [Method] System.Xml.XPath.XPathNodeIterator SelectDescendants(System.String name, System.String namespaceURI, System.Boolean matchSelf)
  - [Method] System.Xml.XPath.XPathNodeIterator SelectDescendants(System.Xml.XPath.XPathNodeType type, System.Boolean matchSelf)
  - [Method] System.Xml.XPath.XPathNavigator SelectSingleNode(System.String xpath)
  - [Method] System.Xml.XPath.XPathNavigator SelectSingleNode(System.String xpath, System.Xml.IXmlNamespaceResolver resolver)
  - [Method] System.Xml.XPath.XPathNavigator SelectSingleNode(System.Xml.XPath.XPathExpression expression)
  - [Method] System.Void SetTypedValue(System.Object typedValue)
  - [Method] System.Void SetValue(System.String value)
  - [Method] System.Void WriteSubtree(System.Xml.XmlWriter writer)

```
