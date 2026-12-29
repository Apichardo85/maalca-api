using Microsoft.EntityFrameworkCore;
using Maalca.Domain.Entities;
using Maalca.Domain.Enums;

namespace Maalca.Infrastructure.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<Affiliate> Affiliates => Set<Affiliate>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Service> Services => Set<Service>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<TeamMember> TeamMembers => Set<TeamMember>();
    public DbSet<TimeEntry> TimeEntries => Set<TimeEntry>();
    public DbSet<StaffTask> StaffTasks => Set<StaffTask>();
    public DbSet<InventoryItem> InventoryItems => Set<InventoryItem>();
    public DbSet<ProductDocument> ProductDocuments => Set<ProductDocument>();
    public DbSet<InventoryMovement> InventoryMovements => Set<InventoryMovement>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<InventoryReceipt> InventoryReceipts => Set<InventoryReceipt>();
    public DbSet<InventoryReceiptLine> InventoryReceiptLines => Set<InventoryReceiptLine>();
    public DbSet<InventoryLot> InventoryLots => Set<InventoryLot>();
    public DbSet<Asset> Assets => Set<Asset>();
    public DbSet<CustomerSite> CustomerSites => Set<CustomerSite>();
    public DbSet<AssetEvent> AssetEvents => Set<AssetEvent>();
    public DbSet<QualityPlan> QualityPlans => Set<QualityPlan>();
    public DbSet<QualityParameter> QualityParameters => Set<QualityParameter>();
    public DbSet<QualityInspection> QualityInspections => Set<QualityInspection>();
    public DbSet<QualityReading> QualityReadings => Set<QualityReading>();
    public DbSet<WorkOrder> WorkOrders => Set<WorkOrder>();
    public DbSet<WorkOrderPart> WorkOrderParts => Set<WorkOrderPart>();
    public DbSet<AssetRental> AssetRentals => Set<AssetRental>();
    public DbSet<AssetRentalCharge> AssetRentalCharges => Set<AssetRentalCharge>();
    public DbSet<ProductIngredient> ProductIngredients => Set<ProductIngredient>();
    public DbSet<Recipe> Recipes => Set<Recipe>();
    public DbSet<RecipeIngredient> RecipeIngredients => Set<RecipeIngredient>();
    public DbSet<Combo> Combos => Set<Combo>();
    public DbSet<ComboRecipe> ComboRecipes => Set<ComboRecipe>();
    public DbSet<ComboServing> ComboServings => Set<ComboServing>();
    public DbSet<ModifierGroup> ModifierGroups => Set<ModifierGroup>();
    public DbSet<ModifierOption> ModifierOptions => Set<ModifierOption>();
    public DbSet<ProductModifierGroup> ProductModifierGroups => Set<ProductModifierGroup>();
    public DbSet<QueueEntry> QueueEntries => Set<QueueEntry>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceItem> InvoiceItems => Set<InvoiceItem>();
    public DbSet<AuditLogEntry> AuditLogEntries => Set<AuditLogEntry>();
    public DbSet<TableReservation> TableReservations => Set<TableReservation>();
    public DbSet<Lead> Leads => Set<Lead>();
    public DbSet<AgentExecution> AgentExecutions => Set<AgentExecution>();
    public DbSet<UserAffiliateMap> UserAffiliateMaps => Set<UserAffiliateMap>();
    public DbSet<AffiliateMilestone> AffiliateMilestones => Set<AffiliateMilestone>();
    public DbSet<PlatformAdmin> PlatformAdmins => Set<PlatformAdmin>();
    public DbSet<AdminImpersonationLog> AdminImpersonationLogs => Set<AdminImpersonationLog>();
    public DbSet<AffiliateNote> AffiliateNotes => Set<AffiliateNote>();
    public DbSet<SupportTicket> SupportTickets => Set<SupportTicket>();
    public DbSet<SupportTicketMessage> SupportTicketMessages => Set<SupportTicketMessage>();
    public DbSet<SupportRequestType> SupportRequestTypes => Set<SupportRequestType>();
    public DbSet<SupportPlanQuota> SupportPlanQuotas => Set<SupportPlanQuota>();
    public DbSet<PlatformAdminPushSubscription> PlatformAdminPushSubscriptions => Set<PlatformAdminPushSubscription>();
    public DbSet<ChangeSet> ChangeSets => Set<ChangeSet>();
    public DbSet<ChangeRecord> ChangeRecords => Set<ChangeRecord>();
    public DbSet<Canal> Canales => Set<Canal>();
    public DbSet<EventoInteraccion> EventosInteraccion => Set<EventoInteraccion>();
    public DbSet<StripeProcessedEvent> StripeProcessedEvents => Set<StripeProcessedEvent>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<ScreenAd> ScreenAds => Set<ScreenAd>();
    public DbSet<Screen> Screens => Set<Screen>();
    public DbSet<ScreenWall> ScreenWalls => Set<ScreenWall>();
    public DbSet<ScreenDevice> ScreenDevices => Set<ScreenDevice>();
    public DbSet<PlatformAddOn> PlatformAddOns => Set<PlatformAddOn>();
    public DbSet<AffiliateAddOn> AffiliateAddOns => Set<AffiliateAddOn>();
    public DbSet<PlatformContent> PlatformContents => Set<PlatformContent>();
    public DbSet<PlatformMedia> PlatformMedia => Set<PlatformMedia>();
    public DbSet<BusinessTypeShowcase> BusinessTypeShowcases => Set<BusinessTypeShowcase>();
    public DbSet<PlatformFeature> PlatformFeatures => Set<PlatformFeature>();
    public DbSet<PlatformFaq> PlatformFaqs => Set<PlatformFaq>();
    public DbSet<PlatformSection> PlatformSections => Set<PlatformSection>();
    public DbSet<ProspectIntake> ProspectIntakes => Set<ProspectIntake>();
    public DbSet<ModulePlanRule> ModulePlanRules => Set<ModulePlanRule>();
    public DbSet<ModulePricing> ModulePricings => Set<ModulePricing>();
    public DbSet<PriceTier> PriceTiers => Set<PriceTier>();
    public DbSet<CountryTier> CountryTiers => Set<CountryTier>();
    public DbSet<PricingSettings> PricingSettings => Set<PricingSettings>();
    public DbSet<TimeBlock> TimeBlocks => Set<TimeBlock>();
    public DbSet<Proposal> Proposals => Set<Proposal>();
    public DbSet<ProposalItem> ProposalItems => Set<ProposalItem>();
    public DbSet<Activity> Activities => Set<Activity>();
    public DbSet<Causa> Causas => Set<Causa>();
    public DbSet<ServiceCategoryGroup> ServiceCategoryGroups => Set<ServiceCategoryGroup>();
    public DbSet<ServiceCategory> ServiceCategories => Set<ServiceCategory>();
    public DbSet<ServiceType> ServiceTypes => Set<ServiceType>();
    public DbSet<ServiceSession> ServiceSessions => Set<ServiceSession>();
    public DbSet<ServiceCount> ServiceCounts => Set<ServiceCount>();
    public DbSet<ExternalCheckout> ExternalCheckouts => Set<ExternalCheckout>();
    public DbSet<OwnerNotification> OwnerNotifications => Set<OwnerNotification>();
    public DbSet<EmailEvent> EmailEvents => Set<EmailEvent>();
    public DbSet<CommunitySignup> CommunitySignups => Set<CommunitySignup>();
    public DbSet<PushSubscription> PushSubscriptions => Set<PushSubscription>();
    public DbSet<OrderPushSubscription> OrderPushSubscriptions => Set<OrderPushSubscription>();
    public DbSet<Donation> Donations => Set<Donation>();
    public DbSet<CommunityProgram> CommunityPrograms => Set<CommunityProgram>();
    public DbSet<VehicleListing> VehicleListings => Set<VehicleListing>();
    public DbSet<Work> Works => Set<Work>();
    public DbSet<WorkPurchase> WorkPurchases => Set<WorkPurchase>();
    public DbSet<WorkPurchaseSplit> WorkPurchaseSplits => Set<WorkPurchaseSplit>();
    public DbSet<WorkPrintEdition> WorkPrintEditions => Set<WorkPrintEdition>();
    public DbSet<WorkSale> WorkSales => Set<WorkSale>();
    public DbSet<RoyaltyPayment> RoyaltyPayments => Set<RoyaltyPayment>();
    public DbSet<WorkChapter> WorkChapters => Set<WorkChapter>();
    public DbSet<WorkTranslationSettings> WorkTranslationSettings => Set<WorkTranslationSettings>();
    public DbSet<WorkChapterTranslation> WorkChapterTranslations => Set<WorkChapterTranslation>();
    public DbSet<ImprintAuthor> ImprintAuthors => Set<ImprintAuthor>();
    public DbSet<ImprintInvitation> ImprintInvitations => Set<ImprintInvitation>();
    public DbSet<ImprintContractTemplate> ImprintContractTemplates => Set<ImprintContractTemplate>();
    public DbSet<ImprintContractSignature> ImprintContractSignatures => Set<ImprintContractSignature>();
    public DbSet<WorkTranslationReviewer> WorkTranslationReviewers => Set<WorkTranslationReviewer>();
    public DbSet<PlatformSettings> PlatformSettings => Set<PlatformSettings>();
    public DbSet<LiteraryProfile> LiteraryProfiles => Set<LiteraryProfile>();
    public DbSet<ImprintCollection> ImprintCollections => Set<ImprintCollection>();
    public DbSet<Reader> Readers => Set<Reader>();
    public DbSet<ReaderClubSettings> ReaderClubSettings => Set<ReaderClubSettings>();
    public DbSet<ReaderLetter> ReaderLetters => Set<ReaderLetter>();
    public DbSet<ReaderLetterDelivery> ReaderLetterDeliveries => Set<ReaderLetterDelivery>();
    public DbSet<ReaderProgress> ReaderProgress => Set<ReaderProgress>();
    public DbSet<VehicleLead> VehicleLeads => Set<VehicleLead>();
    public DbSet<PriceList> PriceLists => Set<PriceList>();
    public DbSet<PriceListItem> PriceListItems => Set<PriceListItem>();
    public DbSet<ShippingMethod> ShippingMethods => Set<ShippingMethod>();
    public DbSet<CarrierAccount> CarrierAccounts => Set<CarrierAccount>();
    public DbSet<IntegrationConnection> IntegrationConnections => Set<IntegrationConnection>();
    public DbSet<IntegrationProvider> IntegrationProviders => Set<IntegrationProvider>();
    public DbSet<ExternalLink> ExternalLinks => Set<ExternalLink>();
    public DbSet<IntegrationEvent> IntegrationEvents => Set<IntegrationEvent>();
    public DbSet<IntegrationJob> IntegrationJobs => Set<IntegrationJob>();
    public DbSet<SyncPolicy> SyncPolicies => Set<SyncPolicy>();
    public DbSet<FiscalProfile> FiscalProfiles => Set<FiscalProfile>();
    public DbSet<FiscalSequence> FiscalSequences => Set<FiscalSequence>();
    public DbSet<ElectronicInvoice> ElectronicInvoices => Set<ElectronicInvoice>();
    public DbSet<ElectronicInvoiceItem> ElectronicInvoiceItems => Set<ElectronicInvoiceItem>();
    public DbSet<ElectronicInvoiceEvent> ElectronicInvoiceEvents => Set<ElectronicInvoiceEvent>();
    public DbSet<FiscalWebhookEvent> FiscalWebhookEvents => Set<FiscalWebhookEvent>();
    public DbSet<AgentDefinition> AgentDefinitions => Set<AgentDefinition>();
    public DbSet<AgentProvider> AgentProviders => Set<AgentProvider>();
    public DbSet<AgentModel> AgentModels => Set<AgentModel>();
    public DbSet<AgentJob> AgentJobs => Set<AgentJob>();
    public DbSet<AgentControl> AgentControls => Set<AgentControl>();
    public DbSet<BrandProfile> BrandProfiles => Set<BrandProfile>();
    public DbSet<AgentAffiliatePlan> AgentAffiliatePlans => Set<AgentAffiliatePlan>();
    public DbSet<ContentItem> ContentItems => Set<ContentItem>();
    public DbSet<StoreCustomer> StoreCustomers => Set<StoreCustomer>();
    public DbSet<Contract> Contracts => Set<Contract>();
    public DbSet<Expense> Expenses => Set<Expense>();
    public DbSet<WaterQualityTest> WaterQualityTests => Set<WaterQualityTest>();
    public DbSet<WaterMaintenanceLog> WaterMaintenanceLogs => Set<WaterMaintenanceLog>();
    public DbSet<ReceivablesSettings> ReceivablesSettings => Set<ReceivablesSettings>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<ContractTemplate> ContractTemplates => Set<ContractTemplate>();
    public DbSet<ContainerType> ContainerTypes => Set<ContainerType>();
    public DbSet<Anaquel> Anaqueles => Set<Anaquel>();
    public DbSet<ContainerMovement> ContainerMovements => Set<ContainerMovement>();
    public DbSet<Vehicle> Vehicles => Set<Vehicle>();
    public DbSet<DeliveryRoute> DeliveryRoutes => Set<DeliveryRoute>();
    public DbSet<RouteStop> RouteStops => Set<RouteStop>();
#pragma warning disable CS0618 // Sin uso, pero la tabla sigue en la base hasta el despliegue de limpieza.
    public DbSet<RouteStopLine> RouteStopLines => Set<RouteStopLine>();
#pragma warning restore CS0618
    public DbSet<ServiceZone> ServiceZones => Set<ServiceZone>();
    public DbSet<CargoRate> CargoRates => Set<CargoRate>();
    public DbSet<PickupRequest> PickupRequests => Set<PickupRequest>();
    public DbSet<PickupRequestLine> PickupRequestLines => Set<PickupRequestLine>();
    public DbSet<ShipmentPiece> ShipmentPieces => Set<ShipmentPiece>();
    public DbSet<TrackingLink> TrackingLinks => Set<TrackingLink>();
    public DbSet<NotificationSubscription> NotificationSubscriptions => Set<NotificationSubscription>();
    public DbSet<NotificationDelivery> NotificationDeliveries => Set<NotificationDelivery>();
    public DbSet<RouteTemplate> RouteTemplates => Set<RouteTemplate>();
    public DbSet<RouteCrewMember> RouteCrewMembers => Set<RouteCrewMember>();
    public DbSet<FuelEntry> FuelEntries => Set<FuelEntry>();
    public DbSet<Skill> Skills => Set<Skill>();
    public DbSet<TeamMemberSkill> TeamMemberSkills => Set<TeamMemberSkill>();
    public DbSet<CustomerRequirement> CustomerRequirements => Set<CustomerRequirement>();
    public DbSet<Carrier> Carriers => Set<Carrier>();
    public DbSet<Shipment> Shipments => Set<Shipment>();
    public DbSet<RouteTemplateStop> RouteTemplateStops => Set<RouteTemplateStop>();
    public DbSet<VehiclePosition> VehiclePositions => Set<VehiclePosition>();
    public DbSet<Delivery> Deliveries => Set<Delivery>();
    public DbSet<DeliveryItem> DeliveryItems => Set<DeliveryItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // User
        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.Email).IsUnique();
            entity.Property(e => e.Email).IsRequired();
            entity.Property(e => e.PasswordHash).IsRequired();
            entity.HasOne(e => e.Affiliate)
                  .WithMany(a => a.Users)
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        // Affiliate
        modelBuilder.Entity<Affiliate>(entity =>
        {
            entity.Property(e => e.BillingInterval).HasMaxLength(8);
            entity.Property(e => e.StoreSignupMode).HasMaxLength(20);
            entity.Property(e => e.StoreLayout).HasMaxLength(20).HasDefaultValue("boutique");
            entity.Property(e => e.StoreSaleMode).HasMaxLength(10).HasDefaultValue("buy");
            entity.Property(e => e.StoreQuoteShowPrices).HasDefaultValue(true);
            entity.Property(e => e.Locations).HasDefaultValue(1);
            entity.Property(e => e.StoreSignupNote).HasMaxLength(500);
            entity.Property(e => e.StoreSignupFields).HasMaxLength(1000);
            entity.Property(e => e.NotificationEmail).HasMaxLength(200);
            entity.Property(e => e.ProposalDefaultTerms).HasMaxLength(2000);
            entity.Property(e => e.LanguagePolicy).HasMaxLength(20).HasDefaultValue("visitor");
            entity.Property(e => e.SalesTaxRate).HasPrecision(6, 3);
            entity.Property(e => e.SalesTaxState).HasMaxLength(2);
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired();
            entity.Property(e => e.PickupNewCustomerLimit).HasPrecision(10, 2);
            entity.Property(e => e.Description).HasMaxLength(1000);
            entity.Property(e => e.PrimaryColor).HasMaxLength(7);
            entity.Property(e => e.Slug).HasMaxLength(100);
            entity.HasIndex(e => e.Slug).IsUnique().HasFilter("\"Slug\" IS NOT NULL");
            entity.Property(e => e.ModulosActivos).HasMaxLength(200);
            entity.Property(e => e.ModulosCortesia).HasMaxLength(200);
            entity.Property(e => e.StripeCustomerId).HasMaxLength(255);
            entity.Property(e => e.StripeSubscriptionId).HasMaxLength(255);
            entity.Property(e => e.StripeConnectAccountId).HasMaxLength(255);
            entity.Property(e => e.Country).HasMaxLength(2);
            entity.Property(e => e.Language).HasMaxLength(2);
            entity.HasIndex(e => e.StripeCustomerId);
            entity.HasIndex(e => e.StripeConnectAccountId);
        });

        // StripeProcessedEvent
        modelBuilder.Entity<StripeProcessedEvent>(entity =>
        {
            entity.HasKey(e => e.EventId);
            entity.Property(e => e.EventId).HasMaxLength(255);
        });

        modelBuilder.Entity<EmailEvent>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.SvixId).HasMaxLength(255).IsRequired();
            entity.Property(e => e.EventType).HasMaxLength(64).IsRequired();
            entity.Property(e => e.ResendEmailId).HasMaxLength(255);
            entity.Property(e => e.ToEmail).HasMaxLength(320);
            entity.Property(e => e.Subject).HasMaxLength(500);
            entity.Property(e => e.ClickedUrl).HasMaxLength(2000);
            entity.HasIndex(e => e.SvixId).IsUnique();
            entity.HasIndex(e => e.ResendEmailId);
            entity.HasIndex(e => e.OccurredAt);
        });

        // Order
        modelBuilder.Entity<Order>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ItemsJson).IsRequired();
            entity.Property(e => e.Currency).HasMaxLength(3).IsRequired();
            entity.Property(e => e.Subtotal).HasPrecision(18, 2);
            entity.Property(e => e.Tax).HasPrecision(18, 2);
            entity.Property(e => e.TaxRate).HasPrecision(6, 3);
            entity.Property(e => e.Tip).HasPrecision(18, 2);
            entity.Property(e => e.Total).HasPrecision(18, 2);
            entity.Property(e => e.StripeCheckoutSessionId).HasMaxLength(255);
            entity.Property(e => e.StripePaymentIntentId).HasMaxLength(255);
            entity.Property(e => e.TableNumber).HasMaxLength(20);
            entity.HasIndex(e => e.CustomerId);
            entity.Property(e => e.TrackingToken).HasMaxLength(64);
            entity.HasIndex(e => e.TrackingToken).IsUnique();
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.CreatedAt });
            entity.Property(e => e.PriceListName).HasMaxLength(120);
            entity.HasIndex(e => e.StoreCustomerId);
            entity.Property(e => e.FulfillmentType).HasMaxLength(20);
            entity.Property(e => e.ShippingMethodName).HasMaxLength(120);
            entity.Property(e => e.ShippingCost).HasPrecision(18, 2);
            entity.Property(e => e.ShipToName).HasMaxLength(120);
            entity.Property(e => e.ShipToLine1).HasMaxLength(200);
            entity.Property(e => e.ShipToLine2).HasMaxLength(200);
            entity.Property(e => e.ShipToCity).HasMaxLength(100);
            entity.Property(e => e.ShipToState).HasMaxLength(50);
            entity.Property(e => e.ShipToZip).HasMaxLength(20);
            entity.Property(e => e.ShippingCarrier).HasMaxLength(30);
            entity.Property(e => e.TrackingNumber).HasMaxLength(80);
            // Una cotización aceptada genera a lo sumo un pedido (conversión idempotente).
            entity.HasIndex(e => e.ProposalId).IsUnique().HasFilter("\"ProposalId\" IS NOT NULL");
        });

        modelBuilder.Entity<PriceList>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(120).IsRequired();
            entity.Property(e => e.Description).HasMaxLength(500);
            entity.Property(e => e.DiscountPercent).HasPrecision(5, 2);
            entity.Property(e => e.MinOrderAmount).HasPrecision(18, 2);
            entity.HasOne(e => e.Affiliate).WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.AffiliateId);
        });

        modelBuilder.Entity<PriceListItem>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Price).HasPrecision(18, 2);
            entity.HasOne(e => e.PriceList).WithMany(l => l.Items).HasForeignKey(e => e.PriceListId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.PriceListId, e.ItemId }).IsUnique();
        });

        modelBuilder.Entity<StoreCustomer>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.SupabaseUserId).HasMaxLength(64).IsRequired();
            entity.Property(e => e.Email).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Name).HasMaxLength(120).IsRequired();
            entity.Property(e => e.Phone).HasMaxLength(30);
            entity.Property(e => e.BusinessName).HasMaxLength(160);
            entity.Property(e => e.TaxId).HasMaxLength(40);
            entity.Property(e => e.Message).HasMaxLength(500);
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.Property(e => e.Notes).HasMaxLength(1000);
            entity.Property(e => e.Address).HasMaxLength(250);
            entity.Property(e => e.GpsLat).HasPrecision(9, 6);
            entity.Property(e => e.GpsLng).HasPrecision(9, 6);
            entity.Property(e => e.DeliveryFrequency).HasMaxLength(20);
            entity.HasOne(e => e.Affiliate).WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            // Borrar una lista deja a sus miembros a precio público (no los borra).
            entity.HasOne(e => e.PriceList).WithMany().HasForeignKey(e => e.PriceListId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => new { e.AffiliateId, e.SupabaseUserId }).IsUnique();
            entity.HasIndex(e => new { e.AffiliateId, e.Status });
            // Cuenta de tienda ↔ cliente del CRM por llave (no por email).
            entity.HasOne(e => e.Customer).WithMany().HasForeignKey(e => e.CustomerId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => e.CustomerId);
        });

        modelBuilder.Entity<ShippingMethod>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(120).IsRequired();
            entity.Property(e => e.NameEn).HasMaxLength(120);
            entity.Property(e => e.Price).HasPrecision(18, 2);
            entity.Property(e => e.FreeOverAmount).HasPrecision(18, 2);
            entity.HasOne(e => e.Affiliate).WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.AffiliateId);
        });

        modelBuilder.Entity<CarrierAccount>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Provider).HasMaxLength(30).IsRequired();
            entity.Property(e => e.Service).HasMaxLength(40).IsRequired();
            entity.Property(e => e.Package).HasMaxLength(40).IsRequired();
            entity.Property(e => e.ApiKeyLast4).HasMaxLength(8);
            entity.Property(e => e.LengthIn).HasPrecision(10, 2);
            entity.Property(e => e.WidthIn).HasPrecision(10, 2);
            entity.Property(e => e.HeightIn).HasPrecision(10, 2);
            entity.Property(e => e.BoxWeightOz).HasPrecision(10, 2);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.Provider }).IsUnique();
            entity.HasOne(e => e.Connection).WithMany().HasForeignKey(e => e.ConnectionId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => e.ConnectionId).IsUnique().HasFilter("\"ConnectionId\" IS NOT NULL");
        });

        modelBuilder.Entity<IntegrationConnection>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Provider).HasMaxLength(30).IsRequired();
            entity.Property(e => e.Kind).HasMaxLength(20).IsRequired();
            entity.Property(e => e.CredentialsLast4).HasMaxLength(8);
            entity.Property(e => e.ExternalId).HasMaxLength(80);
            entity.Property(e => e.ExternalName).HasMaxLength(200);
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.Provider }).IsUnique();
            // Capa de integraciones (F0): FK al catálogo. Nula solo hasta el relleno; luego (negocio, proveedor) es único.
            entity.HasOne(e => e.ProviderRef).WithMany().HasForeignKey(e => e.ProviderId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.AffiliateId, e.ProviderId }).IsUnique().HasFilter("\"ProviderId\" IS NOT NULL");
            entity.Property(e => e.Capabilities).HasDefaultValue(IntegrationCapability.None);
        });

        modelBuilder.Entity<IntegrationProvider>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Key).HasMaxLength(30).IsRequired();
            entity.Property(e => e.Name).HasMaxLength(80).IsRequired();
            entity.Property(e => e.Category).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(e => e.AuthKind).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.HasIndex(e => e.Key).IsUnique();
            // Siembra con ids fijos: el código referencia estos proveedores por IntegrationProvider.WellKnown.
            var seededAt = new DateTime(2026, 12, 29, 0, 0, 0, DateTimeKind.Utc);
            entity.HasData(
                new IntegrationProvider { Id = IntegrationProvider.WellKnown.Clover, Key = IntegrationProvider.Keys.Clover, Name = "Clover",
                    Category = IntegrationCategory.Pos, Capabilities = IntegrationCapability.PosSales, AuthKind = IntegrationAuthKind.MerchantToken,
                    IsActive = true, SortOrder = 10, CreatedAt = seededAt },
                new IntegrationProvider { Id = IntegrationProvider.WellKnown.UnitedBridge, Key = IntegrationProvider.Keys.UnitedBridge, Name = "United Bridge",
                    Category = IntegrationCategory.Shipping, Capabilities = IntegrationCapability.ShippingLabel, AuthKind = IntegrationAuthKind.ApiKey,
                    IsActive = true, SortOrder = 40, CreatedAt = seededAt },
                new IntegrationProvider { Id = IntegrationProvider.WellKnown.Facebook, Key = IntegrationProvider.Keys.Facebook, Name = "Facebook",
                    Category = IntegrationCategory.Social, Capabilities = IntegrationCapability.SocialPublish, AuthKind = IntegrationAuthKind.OAuth,
                    IsActive = true, SortOrder = 70, CreatedAt = seededAt });
        });

        modelBuilder.Entity<ExternalLink>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ExternalType).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(e => e.ExternalId).HasMaxLength(120).IsRequired();
            entity.Property(e => e.ExternalVersion).HasMaxLength(80);
            entity.HasOne(e => e.Connection).WithMany().HasForeignKey(e => e.ConnectionId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Order>().WithMany().HasForeignKey(e => e.OrderId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<InventoryItem>().WithMany().HasForeignKey(e => e.CatalogItemId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Customer>().WithMany().HasForeignKey(e => e.CustomerId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Payment>().WithMany().HasForeignKey(e => e.PaymentId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Invoice>().WithMany().HasForeignKey(e => e.InvoiceId).OnDelete(DeleteBehavior.Cascade);
            // Un id externo apunta a un solo registro local por conexión, y un registro local tiene un solo par por conexión.
            entity.HasIndex(e => new { e.ConnectionId, e.ExternalType, e.ExternalId }).IsUnique();
            entity.HasIndex(e => new { e.ConnectionId, e.OrderId }).IsUnique().HasFilter("\"OrderId\" IS NOT NULL");
            entity.HasIndex(e => new { e.ConnectionId, e.CatalogItemId }).IsUnique().HasFilter("\"CatalogItemId\" IS NOT NULL");
            entity.HasIndex(e => new { e.ConnectionId, e.CustomerId }).IsUnique().HasFilter("\"CustomerId\" IS NOT NULL");
            entity.HasIndex(e => new { e.ConnectionId, e.PaymentId }).IsUnique().HasFilter("\"PaymentId\" IS NOT NULL");
            entity.HasIndex(e => new { e.ConnectionId, e.InvoiceId }).IsUnique().HasFilter("\"InvoiceId\" IS NOT NULL");
            entity.HasIndex(e => e.AffiliateId);
            entity.ToTable(t => t.HasCheckConstraint("CK_ExternalLink_OneSubject", IntegrationSubjectCheck.Sql("ExternalType", required: true)));
        });

        modelBuilder.Entity<IntegrationEvent>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ExternalEventId).HasMaxLength(200).IsRequired();
            entity.Property(e => e.EventType).HasMaxLength(100).IsRequired();
            entity.Property(e => e.Payload).IsRequired();
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(e => e.LastError).HasMaxLength(1000);
            entity.HasOne(e => e.Connection).WithMany().HasForeignKey(e => e.ConnectionId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.ConnectionId, e.ExternalEventId }).IsUnique();
            entity.HasIndex(e => new { e.Status, e.ReceivedAt });
            entity.HasIndex(e => e.AffiliateId);
        });

        modelBuilder.Entity<IntegrationJob>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Operation).HasMaxLength(60).IsRequired();
            entity.Property(e => e.IdempotencyKey).HasMaxLength(120).IsRequired();
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(e => e.SubjectType).HasConversion<string>().HasMaxLength(20);
            entity.Property(e => e.LastError).HasMaxLength(1000);
            entity.HasOne(e => e.Connection).WithMany().HasForeignKey(e => e.ConnectionId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Order>().WithMany().HasForeignKey(e => e.OrderId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<InventoryItem>().WithMany().HasForeignKey(e => e.CatalogItemId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Customer>().WithMany().HasForeignKey(e => e.CustomerId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Payment>().WithMany().HasForeignKey(e => e.PaymentId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Invoice>().WithMany().HasForeignKey(e => e.InvoiceId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.ConnectionId, e.IdempotencyKey }).IsUnique();
            entity.HasIndex(e => new { e.Status, e.NextAttemptAt });
            entity.HasIndex(e => new { e.AffiliateId, e.Status });
            entity.ToTable(t => t.HasCheckConstraint("CK_IntegrationJob_Subject", IntegrationSubjectCheck.Sql("SubjectType", required: false)));
        });

        modelBuilder.Entity<SyncPolicy>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Entity).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(e => e.Mode).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.HasOne(e => e.Connection).WithMany().HasForeignKey(e => e.ConnectionId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.ConnectionId, e.Entity }).IsUnique();
            entity.HasIndex(e => e.AffiliateId);
        });

        // Facturación electrónica (e-CF) — tablas creadas por la migración AddFiscalCore (escrita a mano).
        modelBuilder.Entity<FiscalProfile>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Rnc).HasMaxLength(11).IsRequired();
            entity.Property(e => e.LegalName).HasMaxLength(200).IsRequired();
            entity.Property(e => e.TradeName).HasMaxLength(200);
            entity.Property(e => e.Address).HasMaxLength(100).IsRequired();
            entity.Property(e => e.Province).HasMaxLength(80);
            entity.Property(e => e.Municipality).HasMaxLength(80);
            entity.Property(e => e.Email).HasMaxLength(80);
            entity.Property(e => e.Environment).HasMaxLength(12).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.Property(e => e.Provider).HasMaxLength(30).HasDefaultValue("alanube");
            entity.Property(e => e.ProviderCompanyId).HasMaxLength(80);
            entity.Property(e => e.CertificateIssuer).HasMaxLength(200);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.AffiliateId).IsUnique();
        });

        modelBuilder.Entity<FiscalSequence>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.DocType });
        });

        modelBuilder.Entity<ElectronicInvoice>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Encf).HasMaxLength(13).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.Property(e => e.LegalStatus).HasMaxLength(40);
            entity.Property(e => e.ProviderId).HasMaxLength(80);
            entity.Property(e => e.Provider).HasMaxLength(30).HasDefaultValue("alanube");
            entity.Property(e => e.BuyerRnc).HasMaxLength(11);
            entity.Property(e => e.BuyerName).HasMaxLength(200);
            entity.Property(e => e.Currency).HasMaxLength(3).IsRequired();
            entity.Property(e => e.SecurityCode).HasMaxLength(40);
            entity.Property(e => e.ErrorCode).HasMaxLength(40);
            entity.Property(e => e.Subtotal).HasPrecision(18, 2);
            entity.Property(e => e.Tax).HasPrecision(18, 2);
            entity.Property(e => e.NonBillable).HasPrecision(18, 2);
            entity.Property(e => e.Total).HasPrecision(18, 2);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(e => e.Items).WithOne().HasForeignKey(i => i.InvoiceId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.Encf }).IsUnique();
            entity.HasIndex(e => new { e.AffiliateId, e.CreatedAt });
            entity.HasIndex(e => e.ProviderId);
            // Una venta no se factura dos veces (mismo tipo), salvo que el comprobante anterior haya sido rechazado.
            entity.HasIndex(e => new { e.AffiliateId, e.OrderId, e.DocType }).IsUnique()
                  .HasFilter("\"OrderId\" IS NOT NULL AND \"Status\" <> 'rejected'");
        });

        modelBuilder.Entity<ElectronicInvoiceItem>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Quantity).HasPrecision(18, 4);
            entity.Property(e => e.UnitPrice).HasPrecision(18, 4);
            entity.Property(e => e.Amount).HasPrecision(18, 2);
        });

        modelBuilder.Entity<ElectronicInvoiceEvent>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Source).HasMaxLength(12).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.Property(e => e.LegalStatus).HasMaxLength(40);
            entity.HasOne<ElectronicInvoice>().WithMany().HasForeignKey(e => e.InvoiceId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.InvoiceId);
        });

        modelBuilder.Entity<FiscalWebhookEvent>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.CreatedAt });
        });

        // Orquestador de agentes (fase 1) — tablas creadas por la migración AddAgentCore
        modelBuilder.Entity<AgentDefinition>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Key).HasMaxLength(60).IsRequired();
            entity.Property(e => e.Name).HasMaxLength(120).IsRequired();
            entity.Property(e => e.ModelTier).HasMaxLength(60).IsRequired();
            entity.Property(e => e.Visibility).HasMaxLength(20).IsRequired();
            entity.HasIndex(e => e.Key).IsUnique();
        });

        modelBuilder.Entity<AgentProvider>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Key).HasMaxLength(60).IsRequired();
            entity.Property(e => e.Kind).HasMaxLength(30).IsRequired();
            entity.Property(e => e.BaseUrl).HasMaxLength(300).IsRequired();
            entity.Property(e => e.ApiKeyLast4).HasMaxLength(8);
            entity.HasIndex(e => e.Key).IsUnique();
        });

        modelBuilder.Entity<AgentModel>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Tier).HasMaxLength(60).IsRequired();
            entity.Property(e => e.ProviderKey).HasMaxLength(60).IsRequired();
            entity.Property(e => e.ModelId).HasMaxLength(120).IsRequired();
            entity.Property(e => e.InputPricePerMTok).HasPrecision(12, 4);
            entity.Property(e => e.OutputPricePerMTok).HasPrecision(12, 4);
            entity.HasIndex(e => e.Tier).IsUnique();
        });

        modelBuilder.Entity<AgentJob>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.AgentKey).HasMaxLength(60).IsRequired();
            entity.Property(e => e.Kind).HasMaxLength(20).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.Property(e => e.ErrorCode).HasMaxLength(40);
            entity.Property(e => e.ModelId).HasMaxLength(120);
            entity.Property(e => e.RequestedBy).HasMaxLength(255);
            entity.Property(e => e.CostUsd).HasPrecision(14, 6);
            entity.HasIndex(e => new { e.Status, e.RunAfter });
            entity.HasIndex(e => e.CreatedAt);
        });

        modelBuilder.Entity<AgentControl>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Scope).HasMaxLength(60).IsRequired();
            entity.Property(e => e.UpdatedBy).HasMaxLength(255);
            entity.HasIndex(e => e.Scope).IsUnique();
        });

        modelBuilder.Entity<BrandProfile>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Language).HasMaxLength(10).IsRequired();
            entity.Property(e => e.UpdatedBy).HasMaxLength(255);
            entity.HasIndex(e => e.AffiliateId).IsUnique();
        });

        modelBuilder.Entity<AgentAffiliatePlan>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Networks).HasMaxLength(200).IsRequired();
            entity.Property(e => e.UpdatedBy).HasMaxLength(255);
            entity.HasIndex(e => e.AffiliateId).IsUnique();
        });

        modelBuilder.Entity<ContentItem>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.PlanMonth).HasMaxLength(7).IsRequired();
            entity.Property(e => e.Network).HasMaxLength(20).IsRequired();
            entity.Property(e => e.Occasion).HasMaxLength(120);
            entity.Property(e => e.Title).HasMaxLength(160).IsRequired();
            entity.Property(e => e.Caption).IsRequired();
            entity.Property(e => e.MediaKind).HasMaxLength(10).IsRequired();
            entity.Property(e => e.MediaUrl).HasMaxLength(1000);
            entity.Property(e => e.Status).HasMaxLength(24).IsRequired();
            entity.Property(e => e.Source).HasMaxLength(10).IsRequired();
            entity.Property(e => e.ReviewVerdict).HasMaxLength(10);
            entity.Property(e => e.DecidedBy).HasMaxLength(255);
            entity.Property(e => e.UpdatedBy).HasMaxLength(255);
            entity.HasIndex(e => new { e.AffiliateId, e.PlanMonth });
            entity.HasIndex(e => new { e.Status, e.ScheduledFor });
            entity.Property(e => e.ExternalPostId).HasMaxLength(120);
            entity.Property(e => e.ExternalUrl).HasMaxLength(500);
        });

        // ModulePlanRule — plan mínimo por módulo, editable desde /ops/modulos
        modelBuilder.Entity<ModulePlanRule>(entity =>
        {
            entity.HasKey(e => e.Token);
            entity.Property(e => e.Token).HasMaxLength(40);
            entity.Property(e => e.UpdatedBy).HasMaxLength(255);
        });

        // Precios por módulo y por nivel de país — editables desde /ops/precios
        modelBuilder.Entity<ModulePricing>(entity =>
        {
            entity.HasKey(e => e.Token);
            entity.Property(e => e.Token).HasMaxLength(40);
            entity.Property(e => e.Weight).HasPrecision(6, 2);
            entity.Property(e => e.UpdatedBy).HasMaxLength(255);
        });
        modelBuilder.Entity<PriceTier>(entity =>
        {
            entity.HasKey(e => e.Tier);
            entity.Property(e => e.Tier).ValueGeneratedNever();
            entity.Property(e => e.Name).HasMaxLength(60).IsRequired();
            entity.Property(e => e.Factor).HasPrecision(5, 3);
            entity.Property(e => e.RoundTo).HasPrecision(6, 2);
            entity.Property(e => e.UpdatedBy).HasMaxLength(255);
        });
        modelBuilder.Entity<CountryTier>(entity =>
        {
            entity.HasKey(e => e.Country);
            entity.Property(e => e.Country).HasMaxLength(2);
            entity.Property(e => e.UpdatedBy).HasMaxLength(255);
        });
        modelBuilder.Entity<PricingSettings>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.GrowthUsd).HasPrecision(10, 2);
            entity.Property(e => e.ProfessionalUsd).HasPrecision(10, 2);
            entity.Property(e => e.SoloMarkup).HasPrecision(5, 2);
            entity.Property(e => e.CorporateMinUsd).HasPrecision(10, 2);
            entity.Property(e => e.SetupBaseUsd).HasPrecision(10, 2);
            entity.Property(e => e.SetupGrowthPerWeightUsd).HasPrecision(10, 2);
            entity.Property(e => e.SetupProPerWeightUsd).HasPrecision(10, 2);
            entity.Property(e => e.ExtraLocationFactor).HasPrecision(5, 2);
            entity.Property(e => e.UpdatedBy).HasMaxLength(255);
        });

        // PlatformAddOn — extras de MaalCa editables desde /ops/precios
        modelBuilder.Entity<AffiliateAddOn>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.MonthlyUsd).HasPrecision(10, 2);
            entity.Property(e => e.Notes).HasMaxLength(500);
            entity.Property(e => e.CreatedBy).HasMaxLength(256);
            entity.Property(e => e.EndedBy).HasMaxLength(256);
            entity.HasOne(e => e.Affiliate).WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.PlatformAddOn).WithMany().HasForeignKey(e => e.PlatformAddOnId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => e.PlatformAddOnId);
            // Un mismo extra activo una sola vez por negocio (para más unidades se sube Quantity).
            entity.HasIndex(e => new { e.AffiliateId, e.PlatformAddOnId }).IsUnique().HasFilter("\"EndedAt\" IS NULL");
        });

        modelBuilder.Entity<PlatformAddOn>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Key).HasMaxLength(60).IsRequired();
            entity.HasIndex(e => e.Key).IsUnique();
            entity.Property(e => e.NameEs).HasMaxLength(120).IsRequired();
            entity.Property(e => e.NameEn).HasMaxLength(120).IsRequired();
            entity.Property(e => e.DescEs).HasMaxLength(600).IsRequired();
            entity.Property(e => e.DescEn).HasMaxLength(600).IsRequired();
            entity.Property(e => e.Price).HasPrecision(10, 2);
            entity.Property(e => e.VolumePrice).HasPrecision(10, 2);
            entity.Property(e => e.ApplyTierDiscount).HasDefaultValue(true);
            entity.Property(e => e.UpdatedBy).HasMaxLength(255);
        });

        // PlatformContent — overrides del copy del sitio, editables desde /ops/sitio
        modelBuilder.Entity<PlatformContent>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Key).HasMaxLength(120).IsRequired();
            entity.HasIndex(e => e.Key).IsUnique();
            entity.Property(e => e.Es).HasMaxLength(4000);
            entity.Property(e => e.En).HasMaxLength(4000);
            entity.Property(e => e.UpdatedBy).HasMaxLength(255);
        });

        // Contenido de plataforma de la home de maalca.com (/ops/sitio). Sin AffiliateId: la home no lee
        // clientes; el único enlace a un afiliado es el espacio demo, por FK.
        modelBuilder.Entity<PlatformMedia>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Kind).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(e => e.Lang).HasMaxLength(2);
            entity.Property(e => e.Url).HasMaxLength(1000);
            entity.Property(e => e.YouTubeId).HasMaxLength(11);
            entity.Property(e => e.PosterUrl).HasMaxLength(1000);
            entity.Property(e => e.AltEs).HasMaxLength(300);
            entity.Property(e => e.AltEn).HasMaxLength(300);
            entity.Property(e => e.UpdatedBy).HasMaxLength(255);
        });

        modelBuilder.Entity<BusinessTypeShowcase>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.BusinessType).IsUnique();
            entity.Property(e => e.TitleEs).HasMaxLength(160);
            entity.Property(e => e.TitleEn).HasMaxLength(160);
            entity.Property(e => e.SummaryEs).HasMaxLength(1200);
            entity.Property(e => e.SummaryEn).HasMaxLength(1200);
            entity.Property(e => e.UpdatedBy).HasMaxLength(255);
            entity.Property(e => e.FeaturedModules).HasMaxLength(500);
            entity.HasOne(e => e.VideoEs).WithMany().HasForeignKey(e => e.VideoEsId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(e => e.VideoEn).WithMany().HasForeignKey(e => e.VideoEnId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(e => e.DemoAffiliate).WithMany().HasForeignKey(e => e.DemoAffiliateId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<PlatformFeature>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Group).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.HasIndex(e => new { e.Group, e.SortOrder });
            entity.Property(e => e.TitleEs).HasMaxLength(160);
            entity.Property(e => e.TitleEn).HasMaxLength(160);
            entity.Property(e => e.TextEs).HasMaxLength(1200);
            entity.Property(e => e.TextEn).HasMaxLength(1200);
            entity.Property(e => e.VisibleCountries).HasMaxLength(200);
            entity.Property(e => e.UpdatedBy).HasMaxLength(255);
            entity.HasOne(e => e.Media).WithMany().HasForeignKey(e => e.MediaId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<PlatformFaq>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.QuestionEs).HasMaxLength(300);
            entity.Property(e => e.QuestionEn).HasMaxLength(300);
            entity.Property(e => e.AnswerEs).HasMaxLength(2000);
            entity.Property(e => e.AnswerEn).HasMaxLength(2000);
            entity.Property(e => e.UpdatedBy).HasMaxLength(255);
        });

        modelBuilder.Entity<PlatformSection>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Section).HasConversion<string>().HasMaxLength(30).IsRequired();
            entity.HasIndex(e => e.Section).IsUnique();
            entity.Property(e => e.UpdatedBy).HasMaxLength(255);
        });

        // ProspectIntake — levantamientos de prospectos, gestionados desde /ops/levantamientos
        modelBuilder.Entity<ProspectIntake>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.Token).IsUnique();
            entity.HasIndex(e => e.Status);
            entity.Property(e => e.BusinessName).HasMaxLength(160).IsRequired();
            entity.Property(e => e.ContactName).HasMaxLength(120);
            entity.Property(e => e.ContactEmail).HasMaxLength(200);
            entity.Property(e => e.ContactPhone).HasMaxLength(40);
            entity.Property(e => e.Title).HasMaxLength(200).IsRequired();
            entity.Property(e => e.IntroMessage).HasMaxLength(2000);
            entity.Property(e => e.AdvisorName).HasMaxLength(120);
            entity.Property(e => e.AdvisorContact).HasMaxLength(200);
            entity.Property(e => e.Language).HasMaxLength(5).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.Property(e => e.SubmittedIp).HasMaxLength(64);
            entity.Property(e => e.CreatedByEmail).HasMaxLength(255).IsRequired();
            entity.Property(e => e.Notes).HasMaxLength(4000);
        });

        // ScreenAd
        modelBuilder.Entity<ScreenAd>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.MediaUrl).HasMaxLength(500).IsRequired();
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.SortOrder });
        });

        // Screen — Fase 9 Etapa B
        modelBuilder.Entity<Screen>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(120).IsRequired();
            entity.Property(e => e.Language).HasMaxLength(2);
            entity.Property(e => e.CategoryFilter).HasMaxLength(500);
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.SortOrder });
            // Borrar un muro NO borra sus TVs: quedan como pantallas sueltas (su URL sigue viva).
            entity.HasOne(e => e.Wall)
                  .WithMany()
                  .HasForeignKey(e => e.WallId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => e.WallId);
        });

        // ScreenDevice — TVs que reportan señal de vida (monitoreo de pantallas)
        modelBuilder.Entity<ScreenDevice>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.DeviceId).HasMaxLength(64).IsRequired();
            entity.Property(e => e.ShowingKind).HasMaxLength(20);
            entity.Property(e => e.ShowingLabel).HasMaxLength(200);
            entity.Property(e => e.Viewport).HasMaxLength(20);
            entity.Property(e => e.UserAgent).HasMaxLength(300);
            entity.Property(e => e.AppVersion).HasMaxLength(40);
            entity.Property(e => e.PendingCommand).HasMaxLength(20);
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.DeviceId });
            entity.HasIndex(e => e.LastSeenAt);
        });

        // ScreenWall — muros de pantallas sincronizadas
        modelBuilder.Entity<ScreenWall>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(120).IsRequired();
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.AffiliateId);
        });

        // Customer
        modelBuilder.Entity<Customer>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired();
            // Llave de contacto: la calcula Postgres (ver migración AddCustomerContactKeys). Acá solo
            // se declara como generada para que EF nunca intente escribirla y la lea de vuelta después
            // de insertar. El SQL es idéntico al de la migración: si cambia uno, cambian los dos.
            entity.Property(e => e.PhoneKey).HasComputedColumnSql(
                @"CASE WHEN length(regexp_replace(COALESCE(""Phone"", ''), '[^0-9]', '', 'g')) >= 10 THEN right(regexp_replace(COALESCE(""Phone"", ''), '[^0-9]', '', 'g'), 10) ELSE NULLIF(regexp_replace(COALESCE(""Phone"", ''), '[^0-9]', '', 'g'), '') END",
                stored: true);
            entity.Property(e => e.EmailKey).HasComputedColumnSql(
                @"NULLIF(lower(btrim(COALESCE(""Email"", ''))), '')", stored: true);
            entity.HasIndex(e => new { e.AffiliateId, e.PhoneKey });
            entity.HasIndex(e => new { e.AffiliateId, e.EmailKey });
            entity.HasOne<Customer>()
                  .WithMany()
                  .HasForeignKey(e => e.PossibleDuplicateOfId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.Property(e => e.GpsLat).HasPrecision(9, 6);
            entity.Property(e => e.GpsLng).HasPrecision(9, 6);
            entity.Property(e => e.BillingCycle).HasMaxLength(20);
            entity.Property(e => e.DeliveryFrequency).HasMaxLength(20);
            entity.HasOne(e => e.Affiliate)
                  .WithMany(a => a.Customers)
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // Service
        modelBuilder.Entity<Service>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired();
            entity.Property(e => e.Price).HasPrecision(18, 2);
            entity.Property(e => e.DescriptionEn).HasMaxLength(1000);
            entity.HasOne(e => e.Affiliate)
                  .WithMany(a => a.Services)
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // Activity -- modulo Eventos/Actividades (backlog 2026-09-25), ver comentario en
        // Activity.cs. Indice compuesto AffiliateId+StartsAt porque la consulta mas comun es
        // "proximos eventos de este afiliado" (dashboard y pagina publica), ordenada por fecha.
        modelBuilder.Entity<Activity>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Title).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Location).HasMaxLength(300);
            entity.Property(e => e.ImageUrl).HasMaxLength(500);
            entity.HasOne(e => e.Affiliate)
                  .WithMany(a => a.Activities)
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.StartsAt });
        });

        // Cobro externo (Zeffy, etc.) -- ver ExternalCheckout.cs. Enums como texto, igual que los
        // Status del resto de la base. Dos relaciones con Affiliate: la de propiedad (cascade) y la
        // FK opcional del botón de donar (SetNull, borrar el cobro devuelve el botón a la cadena normal).
        modelBuilder.Entity<ExternalCheckout>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Provider).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(e => e.FormType).IsRequired().HasMaxLength(40);
            entity.Property(e => e.CampaignSlug).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Locale).HasMaxLength(10);
            entity.Property(e => e.DisplayMode).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(e => e.ProgressSource).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.AffiliateId);
        });

        // Exoneración de cobro -- ver BillingExemptReason. Motivo como texto, igual que los Status.
        modelBuilder.Entity<Affiliate>(entity =>
        {
            entity.Property(a => a.BillingExemptReason).HasConversion<string>().HasMaxLength(20);
            entity.Property(a => a.BillingExemptNote).HasMaxLength(300);
            entity.Ignore(a => a.IsBillingExempt);
            // Inventario por unidad: valores del negocio (los espacios existentes toman estos por defecto).
            entity.Property(a => a.InventoryExpiryAlertDays).HasDefaultValue(60).HasSentinel(-1);
            entity.Property(a => a.InventoryRemovalDays).HasDefaultValue(0);
            entity.Property(a => a.EquipmentPreventiveLeadDays).HasDefaultValue(14).HasSentinel(-1);
        });

        modelBuilder.Entity<Affiliate>()
            .HasOne(a => a.DonationExternalCheckout)
            .WithMany()
            .HasForeignKey(a => a.DonationExternalCheckoutId)
            .OnDelete(DeleteBehavior.SetNull);

        // Causa -- movido de columna JSON en Affiliate a tabla propia (backlog 2026-09-25,
        // migracion MoveCausasToTable), ver comentario en Causa.cs.
        // ── Registro de servicios (ver ServiceLog.cs) ──
        modelBuilder.Entity<ServiceCategoryGroup>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(80);
            entity.Property(e => e.NameEn).HasMaxLength(80);
            entity.HasOne(e => e.Affiliate).WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.SortOrder });
        });
        modelBuilder.Entity<ServiceCategory>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(80);
            entity.Property(e => e.NameEn).HasMaxLength(80);
            entity.HasOne(e => e.Group).WithMany(g => g.Categories).HasForeignKey(e => e.GroupId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.GroupId, e.SortOrder });
        });
        modelBuilder.Entity<ServiceType>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(120);
            entity.Property(e => e.NameEn).HasMaxLength(120);
            entity.Property(e => e.Unit).IsRequired().HasMaxLength(20);
            entity.HasOne(e => e.Affiliate).WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            // Borrar un grupo o un programa no borra el servicio ni su historial: queda sin categorías / sin programa.
            entity.HasOne(e => e.CategoryGroup).WithMany().HasForeignKey(e => e.CategoryGroupId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(e => e.CommunityProgram).WithMany().HasForeignKey(e => e.CommunityProgramId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => new { e.AffiliateId, e.SortOrder });
        });
        modelBuilder.Entity<ServiceSession>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Notes).HasMaxLength(500);
            entity.HasOne(e => e.ServiceType).WithMany().HasForeignKey(e => e.ServiceTypeId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.OpenedBy).WithMany().HasForeignKey(e => e.OpenedByMapId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => new { e.AffiliateId, e.ServiceDate });
            // Una sola sesión por servicio y día: abrir dos veces devuelve la misma.
            entity.HasIndex(e => new { e.ServiceTypeId, e.ServiceDate }).IsUnique();
        });
        modelBuilder.Entity<ServiceCount>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasOne(e => e.Session).WithMany(s => s.Counts).HasForeignKey(e => e.SessionId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Category).WithMany().HasForeignKey(e => e.CategoryId).OnDelete(DeleteBehavior.Restrict);
            // Postgres no trata NULL como igual en un índice único: dos índices parciales cubren ambos casos.
            entity.HasIndex(e => new { e.SessionId, e.CategoryId }).IsUnique().HasFilter("\"CategoryId\" IS NOT NULL");
            entity.HasIndex(e => e.SessionId).IsUnique().HasFilter("\"CategoryId\" IS NULL").HasDatabaseName("IX_ServiceCounts_SessionId_Total");
        });

        modelBuilder.Entity<Causa>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Title).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Type).IsRequired().HasMaxLength(20);
            entity.Property(e => e.Description).HasMaxLength(500);
            entity.Property(e => e.GoalAmount).HasPrecision(18, 2);
            entity.Property(e => e.CurrentAmount).HasPrecision(18, 2);
            entity.HasOne(e => e.Affiliate)
                  .WithMany(a => a.Causas)
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.SortOrder });
        });

        // Inscripciones públicas de Comunidad (voluntarios y eventos) -- ver CommunitySignup.cs.
        modelBuilder.Entity<CommunitySignup>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Kind).IsRequired().HasMaxLength(20);
            entity.Property(e => e.TargetTitle).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(100);
            entity.Property(e => e.Phone).HasMaxLength(30);
            entity.Property(e => e.Email).HasMaxLength(200);
            entity.Property(e => e.Notes).HasMaxLength(500);
            entity.Property(e => e.Language).IsRequired().HasMaxLength(5);
            entity.Property(e => e.Status).IsRequired().HasMaxLength(20);
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.Status, e.CreatedAt });
            entity.HasIndex(e => e.ActivityId);
        });

        // Avisos para el dueño (badges/campana/push) y suscripciones de Web Push -- ver OwnerNotification.cs.
        modelBuilder.Entity<OwnerNotification>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Type).IsRequired().HasMaxLength(30);
            entity.Property(e => e.Title).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Body).HasMaxLength(500);
            entity.Property(e => e.TitleEn).IsRequired().HasMaxLength(200);
            entity.Property(e => e.BodyEn).HasMaxLength(500);
            entity.Property(e => e.Url).HasMaxLength(200);
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.ReadAt, e.CreatedAt });
        });

        modelBuilder.Entity<PushSubscription>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Endpoint).IsRequired().HasMaxLength(1000);
            entity.Property(e => e.P256dh).IsRequired().HasMaxLength(300);
            entity.Property(e => e.Auth).IsRequired().HasMaxLength(100);
            entity.Property(e => e.Lang).IsRequired().HasMaxLength(5);
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.Endpoint).IsUnique();
            entity.HasIndex(e => e.AffiliateId);
        });

        modelBuilder.Entity<OrderPushSubscription>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Endpoint).IsRequired().HasMaxLength(1000);
            entity.Property(e => e.P256dh).IsRequired().HasMaxLength(300);
            entity.Property(e => e.Auth).IsRequired().HasMaxLength(100);
            entity.Property(e => e.Lang).IsRequired().HasMaxLength(5);
            entity.HasOne(e => e.Order)
                  .WithMany()
                  .HasForeignKey(e => e.OrderId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.OrderId);
            entity.HasIndex(e => new { e.OrderId, e.Endpoint }).IsUnique();
        });

        // Donation -- donaciones reales de Community via Stripe Connect (backlog 2026-09-26),
        // reemplaza Affiliate.CommunityImpact.FundraisingCurrentAmount reportado a mano cuando
        // el afiliado tiene Connect activo, ver comentario en Donation.cs y DonationService.
        modelBuilder.Entity<Donation>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.DonorName).HasMaxLength(200);
            entity.Property(e => e.DonorEmail).HasMaxLength(320);
            entity.Property(e => e.Message).HasMaxLength(500);
            entity.Property(e => e.Currency).HasMaxLength(3).IsRequired();
            entity.Property(e => e.Amount).HasPrecision(18, 2);
            entity.Property(e => e.StripeCheckoutSessionId).HasMaxLength(255);
            entity.Property(e => e.StripePaymentIntentId).HasMaxLength(255);
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.Status, e.CreatedAt });
        });

        // CommunityProgram -- rediseno del modulo "Programas" de Community (backlog
        // 2026-09-26), reemplaza la tabla Service reutilizada -- ver comentario en
        // CommunityProgram.cs sobre el porque del nombre completo (choque con la clase Program
        // top-level de Maalca.Api).
        modelBuilder.Entity<CommunityProgram>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Title).IsRequired().HasMaxLength(200);
            entity.Property(e => e.ImageUrl).HasMaxLength(500);
            entity.Property(e => e.Schedule).HasMaxLength(200);
            entity.Property(e => e.WeekDays).HasMaxLength(100);
            entity.Property(e => e.GoalAmount).HasPrecision(18, 2);
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.SortOrder });
        });

        // VehicleListing -- inventario de vehículos del tipo de negocio Dealer (autoventas). Tabla
        // propia (no InventoryItem + JSON) porque el cliente filtra por varias columnas a la vez
        // (carrocería, marca, año, precio). Ver VehicleListing.cs.
        modelBuilder.Entity<VehicleListing>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Make).IsRequired().HasMaxLength(60);
            entity.Property(e => e.Model).IsRequired().HasMaxLength(80);
            entity.Property(e => e.Trim).HasMaxLength(80);
            entity.Property(e => e.Condition).IsRequired().HasMaxLength(20);
            entity.Property(e => e.Price).HasPrecision(18, 2);
            entity.Property(e => e.CompareAtPrice).HasPrecision(18, 2);
            entity.Property(e => e.MileageUnit).IsRequired().HasMaxLength(2);
            entity.Property(e => e.Transmission).HasMaxLength(20);
            entity.Property(e => e.FuelType).HasMaxLength(20);
            entity.Property(e => e.BodyType).HasMaxLength(20);
            entity.Property(e => e.Drivetrain).HasMaxLength(10);
            entity.Property(e => e.ExteriorColor).HasMaxLength(40);
            entity.Property(e => e.InteriorColor).HasMaxLength(40);
            entity.Property(e => e.Engine).HasMaxLength(60);
            entity.Property(e => e.Vin).HasMaxLength(20);
            entity.Property(e => e.StockNumber).HasMaxLength(40);
            entity.Property(e => e.ImportOrigin).HasMaxLength(20);
            entity.Property(e => e.Status).IsRequired().HasMaxLength(20);
            entity.Property(e => e.ImageUrl).HasMaxLength(500);
            entity.Property(e => e.DescriptionEn).HasMaxLength(2000);
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            // Lista pública (visible + no vendido) y filtros del dashboard.
            entity.HasIndex(e => new { e.AffiliateId, e.IsPubliclyVisible, e.Status });
            entity.HasIndex(e => new { e.AffiliateId, e.Make, e.Model });
            entity.HasIndex(e => new { e.AffiliateId, e.Year });
            entity.HasIndex(e => new { e.AffiliateId, e.Price });
            entity.HasIndex(e => new { e.AffiliateId, e.BodyType });
        });

        // Work / WorkChapter -- obras de un negocio Creator (autor) y sus capítulos. Ver Work.cs.
        modelBuilder.Entity<WorkSale>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Channel).IsRequired().HasMaxLength(20);
            entity.Property(e => e.Format).IsRequired().HasMaxLength(20);
            entity.Property(e => e.Period).IsRequired().HasMaxLength(7);
            entity.Property(e => e.Currency).IsRequired().HasMaxLength(3);
            entity.Property(e => e.Source).IsRequired().HasMaxLength(20);
            entity.Property(e => e.Note).HasMaxLength(500);
            entity.Property(e => e.GrossAmount).HasPrecision(12, 2);
            entity.Property(e => e.NetAmount).HasPrecision(12, 2);
            entity.HasOne(e => e.Work).WithMany().HasForeignKey(e => e.WorkId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.ImprintId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.ImprintId, e.Period });
            entity.HasIndex(e => new { e.ImprintId, e.AuthorAffiliateId });
            entity.HasIndex(e => e.ImportBatchId);
        });

        modelBuilder.Entity<RoyaltyPayment>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Currency).IsRequired().HasMaxLength(3);
            entity.Property(e => e.Amount).HasPrecision(12, 2);
            entity.Property(e => e.Method).HasMaxLength(60);
            entity.Property(e => e.Reference).HasMaxLength(120);
            entity.Property(e => e.Note).HasMaxLength(500);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.ImprintId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.AuthorAffiliateId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.ImprintId, e.AuthorAffiliateId });
        });

        modelBuilder.Entity<WorkPrintEdition>(entity =>
        {
            entity.HasKey(e => e.WorkId);
            entity.Property(e => e.InteriorPath).HasMaxLength(300);
            entity.Property(e => e.CoverPath).HasMaxLength(300);
            entity.Property(e => e.Trim).IsRequired().HasMaxLength(9);
            entity.Property(e => e.Paper).IsRequired().HasMaxLength(10);
            entity.Property(e => e.Finish).IsRequired().HasMaxLength(10);
            entity.Property(e => e.PriceUsd).HasPrecision(10, 2);
            entity.Property(e => e.InteriorStatus).HasMaxLength(20);
            entity.Property(e => e.CoverStatus).HasMaxLength(20);
            entity.Property(e => e.Errors).HasMaxLength(4000);
            entity.HasOne(e => e.Work).WithOne().HasForeignKey<WorkPrintEdition>(e => e.WorkId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<WorkPurchaseSplit>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Party).IsRequired().HasMaxLength(10);
            entity.Property(e => e.Status).IsRequired().HasMaxLength(10);
            entity.Property(e => e.Amount).HasPrecision(10, 2);
            entity.Property(e => e.Percent).HasPrecision(5, 2);
            entity.Property(e => e.StripeTransferId).HasMaxLength(255);
            entity.Property(e => e.Error).HasMaxLength(500);
            entity.HasOne(e => e.Purchase).WithMany().HasForeignKey(e => e.PurchaseId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Affiliate).WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.PurchaseId, e.Party }).IsUnique();
            entity.HasIndex(e => e.AffiliateId);
        });

        modelBuilder.Entity<WorkPurchase>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Format).IsRequired().HasMaxLength(20);
            entity.Property(e => e.Status).IsRequired().HasMaxLength(20);
            entity.Property(e => e.Currency).IsRequired().HasMaxLength(3);
            entity.Property(e => e.Amount).HasPrecision(10, 2);
            entity.Property(e => e.BuyerName).HasMaxLength(200);
            entity.Property(e => e.BuyerEmail).IsRequired().HasMaxLength(256);
            entity.Property(e => e.Language).HasMaxLength(5);
            entity.Property(e => e.StripeCheckoutSessionId).HasMaxLength(255);
            entity.Property(e => e.StripePaymentIntentId).HasMaxLength(255);
            entity.Property(e => e.ShipName).HasMaxLength(200);
            entity.Property(e => e.ShipStreet1).HasMaxLength(200);
            entity.Property(e => e.ShipStreet2).HasMaxLength(200);
            entity.Property(e => e.ShipCity).HasMaxLength(120);
            entity.Property(e => e.ShipState).HasMaxLength(60);
            entity.Property(e => e.ShipPostcode).HasMaxLength(30);
            entity.Property(e => e.ShipCountry).HasMaxLength(2);
            entity.Property(e => e.ShipPhone).HasMaxLength(40);
            entity.Property(e => e.ShippingLevel).HasMaxLength(20);
            entity.Property(e => e.ShippingUsd).HasPrecision(10, 2);
            entity.Property(e => e.PrintCostUsd).HasPrecision(10, 2);
            entity.Property(e => e.PaymentMode).IsRequired().HasMaxLength(10).HasDefaultValue("direct");
            entity.Property(e => e.StripeChargeId).HasMaxLength(255);
            entity.Property(e => e.StripeFeeUsd).HasPrecision(10, 2);
            entity.Property(e => e.SplitNetUsd).HasPrecision(10, 2);
            entity.Property(e => e.LuluPrintJobId).HasMaxLength(40);
            entity.Property(e => e.LuluStatus).HasMaxLength(30);
            entity.Property(e => e.TrackingUrl).HasMaxLength(500);
            entity.Property(e => e.Carrier).HasMaxLength(80);
            entity.Property(e => e.FulfillmentError).HasMaxLength(1000);
            entity.HasIndex(e => e.LuluPrintJobId);
            entity.HasOne(e => e.Work).WithMany().HasForeignKey(e => e.WorkId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Seller).WithMany().HasForeignKey(e => e.SellerAffiliateId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => e.StripeCheckoutSessionId).IsUnique().HasFilter("\"StripeCheckoutSessionId\" IS NOT NULL");
            entity.HasIndex(e => e.StripePaymentIntentId);
            entity.HasIndex(e => new { e.SellerAffiliateId, e.Status, e.CreatedAt });
            entity.HasIndex(e => new { e.WorkId, e.Status });
        });

        modelBuilder.Entity<Work>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Title).IsRequired().HasMaxLength(200);
            entity.Property(e => e.TitleEn).HasMaxLength(200);
            entity.Property(e => e.Subtitle).HasMaxLength(200);
            entity.Property(e => e.Slug).IsRequired().HasMaxLength(120);
            entity.Property(e => e.Kind).IsRequired().HasMaxLength(20);
            entity.Property(e => e.Status).IsRequired().HasMaxLength(20);
            entity.Property(e => e.CoverUrl).HasMaxLength(500);
            entity.Property(e => e.CoverUrlEn).HasMaxLength(500);
            entity.Property(e => e.Isbn).HasMaxLength(20);
            entity.Property(e => e.EbookPriceUsd).HasPrecision(10, 2);
            entity.Property(e => e.PrintIsbn).HasMaxLength(20);
            entity.Property(e => e.Language).HasMaxLength(5);
            entity.Property(e => e.Keywords).HasMaxLength(800);
            entity.Property(e => e.BisacCodes).HasMaxLength(40);
            entity.Property(e => e.StoreDescription).HasMaxLength(4000);
            entity.Property(e => e.StoreDescriptionEn).HasMaxLength(4000);
            entity.Property(e => e.AuthorBio).HasMaxLength(2000);
            entity.Property(e => e.Imprint).HasMaxLength(120);
            entity.Property(e => e.Byline).HasMaxLength(120);
            entity.Property(e => e.ContentNotice).HasMaxLength(300);
            entity.Property(e => e.ReadingAccess).IsRequired().HasMaxLength(20);
            // Token de concurrencia: el UPDATE lleva WHERE "Revision" = <la leída>; si otro guardó en medio, no toca filas.
            entity.Property(e => e.Revision).IsConcurrencyToken();
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.Slug }).IsUnique();
            entity.HasIndex(e => new { e.AffiliateId, e.Status, e.SortOrder });
            // Sello (otro Affiliate). Borrar el sello no borra la obra: solo la desenlaza.
            entity.HasOne<Affiliate>()
                  .WithMany()
                  .HasForeignKey(e => e.ImprintId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => e.ImprintId);
            entity.HasOne<ImprintCollection>()
                  .WithMany()
                  .HasForeignKey(e => e.CollectionId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => e.CollectionId);
        });

        modelBuilder.Entity<LiteraryProfile>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.PhotoUrl).HasMaxLength(500);
            entity.Property(e => e.Bio).HasMaxLength(4000);
            entity.Property(e => e.BioEn).HasMaxLength(4000);
            entity.Property(e => e.FragmentText).HasMaxLength(2000);
            entity.Property(e => e.FragmentTextEn).HasMaxLength(2000);
            entity.Property(e => e.Manifesto).HasMaxLength(4000);
            entity.Property(e => e.ManifestoEn).HasMaxLength(4000);
            entity.Property(e => e.SubmissionsText).HasMaxLength(2000);
            entity.Property(e => e.SubmissionsTextEn).HasMaxLength(2000);
            entity.Property(e => e.SubmissionsEmail).HasMaxLength(254);
            entity.HasOne(e => e.Affiliate).WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Work>().WithMany().HasForeignKey(e => e.FragmentWorkId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => e.AffiliateId).IsUnique();
        });

        modelBuilder.Entity<ImprintCollection>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(80);
            entity.Property(e => e.NameEn).HasMaxLength(80);
            entity.Property(e => e.Slug).IsRequired().HasMaxLength(90);
            entity.Property(e => e.Genre).HasMaxLength(60);
            entity.Property(e => e.GenreEn).HasMaxLength(60);
            entity.Property(e => e.Description).HasMaxLength(600);
            entity.Property(e => e.DescriptionEn).HasMaxLength(600);
            entity.Property(e => e.Color).IsRequired().HasMaxLength(7);
            entity.HasOne(e => e.Imprint).WithMany().HasForeignKey(e => e.ImprintId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.ImprintId, e.Slug }).IsUnique();
            entity.HasIndex(e => new { e.ImprintId, e.SortOrder });
        });

        modelBuilder.Entity<ImprintContractTemplate>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Title).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Body).IsRequired().HasMaxLength(30000);
            entity.Property(e => e.TitleEn).HasMaxLength(200);
            entity.Property(e => e.BodyEn).HasMaxLength(30000);
            entity.Property(e => e.SignerName).HasMaxLength(200);
            entity.HasOne(e => e.Imprint).WithMany().HasForeignKey(e => e.ImprintId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.ImprintId).IsUnique();
        });

        modelBuilder.Entity<ImprintContractSignature>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Language).IsRequired().HasMaxLength(5);
            entity.Property(e => e.Title).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Body).IsRequired();
            entity.Property(e => e.DocumentHash).IsRequired().HasMaxLength(64);
            entity.Property(e => e.SignedByName).IsRequired().HasMaxLength(160);
            entity.Property(e => e.SignedByEmail).HasMaxLength(256);
            entity.Property(e => e.SignedByUserId).HasMaxLength(100);
            entity.Property(e => e.ImprintSignerName).HasMaxLength(200);
            entity.Property(e => e.Ip).HasMaxLength(64);
            entity.Property(e => e.UserAgent).HasMaxLength(400);
            entity.HasOne(e => e.Contract).WithMany().HasForeignKey(e => e.ContractId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.ContractId, e.SignedAt });
        });

        modelBuilder.Entity<WorkTranslationReviewer>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Language).IsRequired().HasMaxLength(5);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(160);
            entity.Property(e => e.Email).IsRequired().HasMaxLength(256);
            entity.Property(e => e.Status).IsRequired().HasMaxLength(20);
            entity.Property(e => e.PricePer1000Usd).HasPrecision(10, 2);
            entity.Property(e => e.QuoteUsd).HasPrecision(10, 2);
            entity.HasOne(e => e.Work).WithMany().HasForeignKey(e => e.WorkId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.WorkId, e.Language, e.Status });
        });

        modelBuilder.Entity<ImprintInvitation>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Email).IsRequired().HasMaxLength(256);
            entity.Property(e => e.Name).HasMaxLength(200);
            entity.Property(e => e.Status).IsRequired().HasMaxLength(20);
            entity.Property(e => e.Rights).IsRequired().HasMaxLength(100);
            entity.Property(e => e.Notes).HasMaxLength(2000);
            entity.Property(e => e.RoyaltyEbookPercent).HasPrecision(5, 2);
            entity.Property(e => e.RoyaltyPrintPercent).HasPrecision(5, 2);
            entity.HasOne(e => e.Imprint).WithMany().HasForeignKey(e => e.ImprintId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.ClaimedAuthorId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<ImprintAuthor>().WithMany().HasForeignKey(e => e.ContractId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => new { e.ImprintId, e.Status });
        });

        modelBuilder.Entity<PlatformSettings>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.UpdatedBy).HasMaxLength(256);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.EditorialImprintId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<ImprintAuthor>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Status).IsRequired().HasMaxLength(20);
            entity.Property(e => e.Rights).IsRequired().HasMaxLength(100);
            entity.Property(e => e.Notes).HasMaxLength(2000);
            entity.Property(e => e.RoyaltyEbookPercent).HasPrecision(5, 2);
            entity.Property(e => e.RoyaltyPrintPercent).HasPrecision(5, 2);
            entity.HasOne(e => e.Imprint)
                  .WithMany()
                  .HasForeignKey(e => e.ImprintId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Author)
                  .WithMany()
                  .HasForeignKey(e => e.AuthorId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.ImprintId, e.AuthorId }).IsUnique();
            entity.HasIndex(e => new { e.AuthorId, e.Status });
        });

        modelBuilder.Entity<WorkChapter>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Title).IsRequired().HasMaxLength(200);
            entity.HasOne(e => e.Work)
                  .WithMany(w => w.Chapters)
                  .HasForeignKey(e => e.WorkId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.WorkId, e.Number }).IsUnique();
        });

        // Traducciones de obras (WorkTranslation.cs). Llave con llave: obra y capítulo por FK.
        modelBuilder.Entity<WorkTranslationSettings>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Language).IsRequired().HasMaxLength(5);
            entity.Property(e => e.Credit).HasMaxLength(200);
            entity.HasOne(e => e.Work)
                  .WithMany()
                  .HasForeignKey(e => e.WorkId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.WorkId, e.Language }).IsUnique();
        });

        modelBuilder.Entity<WorkChapterTranslation>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Language).IsRequired().HasMaxLength(5);
            entity.Property(e => e.Title).HasMaxLength(200);
            entity.Property(e => e.Status).IsRequired().HasMaxLength(20);
            entity.Property(e => e.SourceHash).HasMaxLength(64);
            entity.Property(e => e.ModelId).HasMaxLength(100);
            entity.Property(e => e.CostUsd).HasPrecision(10, 4);
            entity.HasOne(e => e.Work)
                  .WithMany()
                  .HasForeignKey(e => e.WorkId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Chapter)
                  .WithMany()
                  .HasForeignKey(e => e.ChapterId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<WorkTranslationReviewer>()
                  .WithMany()
                  .HasForeignKey(e => e.ValidatedByReviewerId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => new { e.ChapterId, e.Language }).IsUnique();
            entity.HasIndex(e => new { e.WorkId, e.Language });
            entity.HasIndex(e => e.Status);
        });

        // Club de lectores del autor (Reader*, ver ReaderClub.cs).
        modelBuilder.Entity<Reader>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Email).IsRequired().HasMaxLength(254);
            entity.Property(e => e.Name).HasMaxLength(120);
            entity.Property(e => e.Language).IsRequired().HasMaxLength(5);
            entity.Property(e => e.Status).IsRequired().HasMaxLength(20);
            entity.Property(e => e.Source).IsRequired().HasMaxLength(20);
            entity.Property(e => e.StripeCustomerId).HasMaxLength(100);
            entity.Property(e => e.StripeSubscriptionId).HasMaxLength(100);
            entity.Property(e => e.MembershipStatus).IsRequired().HasMaxLength(20);
            entity.HasOne(e => e.Affiliate).WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Work>().WithMany().HasForeignKey(e => e.SourceWorkId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => new { e.AffiliateId, e.Email }).IsUnique();
            entity.HasIndex(e => e.ConfirmToken).IsUnique();
            entity.HasIndex(e => e.StripeSubscriptionId);
        });

        modelBuilder.Entity<ReaderClubSettings>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.LettersPitch).HasMaxLength(600);
            entity.Property(e => e.LettersPitchEn).HasMaxLength(600);
            entity.Property(e => e.MembershipMonthlyPrice).HasPrecision(10, 2);
            entity.Property(e => e.MembershipCurrency).IsRequired().HasMaxLength(3);
            entity.Property(e => e.StripeProductId).HasMaxLength(100);
            entity.Property(e => e.StripePriceId).HasMaxLength(100);
            entity.Property(e => e.StripePriceAmount).HasPrecision(10, 2);
            entity.Property(e => e.StripePriceCurrency).HasMaxLength(3);
            entity.HasOne(e => e.Affiliate).WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.AffiliateId).IsUnique();
        });

        modelBuilder.Entity<ReaderLetter>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Subject).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Audience).IsRequired().HasMaxLength(20);
            entity.Property(e => e.Status).IsRequired().HasMaxLength(20);
            entity.HasOne(e => e.Affiliate).WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.CreatedAt });
            entity.HasIndex(e => e.Status);
        });

        modelBuilder.Entity<ReaderLetterDelivery>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Error).HasMaxLength(300);
            entity.HasOne(e => e.Letter).WithMany().HasForeignKey(e => e.LetterId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Reader).WithMany().HasForeignKey(e => e.ReaderId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.LetterId, e.ReaderId }).IsUnique();
        });

        modelBuilder.Entity<ReaderProgress>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasOne(e => e.Reader).WithMany().HasForeignKey(e => e.ReaderId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Work).WithMany().HasForeignKey(e => e.WorkId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.ReaderId, e.WorkId }).IsUnique();
        });

        // VehicleLead -- interesados de la vitrina Dealer (financiamiento, trade-in, prueba de manejo, consulta).
        // Borrar el vehículo no borra el lead: VehicleListingId pasa a null y VehicleSummary conserva el nombre.
        modelBuilder.Entity<VehicleLead>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.VehicleSummary).HasMaxLength(200);
            entity.Property(e => e.Kind).IsRequired().HasMaxLength(20);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(100);
            entity.Property(e => e.Phone).HasMaxLength(30);
            entity.Property(e => e.Email).HasMaxLength(200);
            entity.Property(e => e.Message).HasMaxLength(1000);
            entity.Property(e => e.Currency).HasMaxLength(3);
            entity.Property(e => e.DownPayment).HasPrecision(18, 2);
            entity.Property(e => e.MonthlyEstimate).HasPrecision(18, 2);
            entity.Property(e => e.TradeMake).HasMaxLength(60);
            entity.Property(e => e.TradeModel).HasMaxLength(80);
            entity.Property(e => e.TradeMileageUnit).HasMaxLength(2);
            entity.Property(e => e.TradeCondition).HasMaxLength(20);
            entity.Property(e => e.Status).IsRequired().HasMaxLength(20);
            entity.Property(e => e.InternalNotes).HasMaxLength(2000);
            entity.Property(e => e.Source).HasMaxLength(20);
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.VehicleListing)
                  .WithMany()
                  .HasForeignKey(e => e.VehicleListingId)
                  .OnDelete(DeleteBehavior.SetNull);
            // Bandeja del dueño: por estado y más recientes primero; y el anti-duplicado del alta pública.
            entity.HasIndex(e => new { e.AffiliateId, e.Status, e.CreatedAt });
            entity.HasIndex(e => new { e.AffiliateId, e.Kind, e.VehicleListingId });
        });

        // Appointment
        modelBuilder.Entity<Appointment>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasOne(e => e.Affiliate)
                  .WithMany(a => a.Appointments)
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Customer)
                  .WithMany()
                  .HasForeignKey(e => e.CustomerId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Service)
                  .WithMany(s => s.Appointments)
                  .HasForeignKey(e => e.ServiceId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.AssignedTo)
                  .WithMany()
                  .HasForeignKey(e => e.AssignedToId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => e.Token).IsUnique();
        });

        // TableReservation — CustomerName/Phone/Email siguen siendo la fuente de verdad del
        // request público (ver comentario en la entidad); CustomerId (tarea #244) es un vínculo
        // opcional agregado después para acumular historial, no reemplaza esos campos.
        modelBuilder.Entity<TableReservation>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasOne(e => e.Affiliate)
                  .WithMany(a => a.TableReservations)
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Customer)
                  .WithMany()
                  .HasForeignKey(e => e.CustomerId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => new { e.AffiliateId, e.Date });
        });

        // Proposal
        modelBuilder.Entity<Proposal>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.CustomerName).IsRequired();
            entity.Property(e => e.Title).IsRequired();
            entity.Property(e => e.Amount).HasPrecision(18, 2);
            entity.Property(e => e.Currency).HasMaxLength(3).IsRequired();
            entity.HasIndex(e => e.Token).IsUnique();
            entity.Property(e => e.ContactName).HasMaxLength(200);
            entity.Property(e => e.TaxLabel).HasMaxLength(40);
            entity.Property(e => e.Terms).HasMaxLength(2000);
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Customer)
                  .WithMany()
                  .HasForeignKey(e => e.CustomerId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.Property(e => e.Source).HasMaxLength(20).HasDefaultValue("manual");
            entity.Property(e => e.Subtotal).HasPrecision(18, 2);
            entity.Property(e => e.Tax).HasPrecision(18, 2);
            entity.HasOne(e => e.StoreCustomer).WithMany().HasForeignKey(e => e.StoreCustomerId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => new { e.AffiliateId, e.Source, e.Status });
        });

        modelBuilder.Entity<ProposalItem>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Description).HasMaxLength(300).IsRequired();
            entity.Property(e => e.Quantity).HasPrecision(18, 3);
            entity.Property(e => e.UnitPrice).HasPrecision(18, 2);
            entity.Property(e => e.DiscountPercent).HasPrecision(5, 2);
            entity.Property(e => e.TaxRate).HasPrecision(6, 3);
            entity.Property(e => e.LineTotal).HasPrecision(18, 2);
            entity.HasOne(e => e.Proposal).WithMany(p => p.Items).HasForeignKey(e => e.ProposalId).OnDelete(DeleteBehavior.Cascade);
            // Borrar un producto no borra cotizaciones históricas: la línea conserva su descripción y precio.
            entity.HasOne(e => e.InventoryItem).WithMany().HasForeignKey(e => e.InventoryItemId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => new { e.ProposalId, e.SortOrder });
        });

        // ProductIngredient (receta: Product -> InventoryItem + cantidad)
        modelBuilder.Entity<ProductIngredient>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Quantity).HasPrecision(18, 3);
            entity.HasOne(e => e.Product)
                  .WithMany()
                  .HasForeignKey(e => e.ProductId)
                  .OnDelete(DeleteBehavior.Cascade);
            // Restrict (no Cascade): borrar un InventoryItem usado en receta debe fallar explícito
            // (ver InventoryService.DeleteInventoryItemAsync), no desaparecer el vínculo en
            // silencio dejando la receta corta sin avisar a nadie.
            entity.HasOne(e => e.InventoryItem)
                  .WithMany()
                  .HasForeignKey(e => e.InventoryItemId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.ProductId, e.InventoryItemId }).IsUnique();
        });

        // ModifierGroup (grupo de modificadores reutilizable, ej. "Guarnición")
        modelBuilder.Entity<ModifierGroup>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired();
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // ModifierOption (opción dentro de un ModifierGroup, con su propio delta de precio)
        modelBuilder.Entity<ModifierOption>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired();
            entity.Property(e => e.PriceDelta).HasPrecision(18, 2);
            entity.HasOne(e => e.ModifierGroup)
                  .WithMany(g => g.Options)
                  .HasForeignKey(e => e.ModifierGroupId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // ProductModifierGroup (junction Product <-> ModifierGroup, reutilizable entre productos)
        modelBuilder.Entity<ProductModifierGroup>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasOne(e => e.Product)
                  .WithMany()
                  .HasForeignKey(e => e.ProductId)
                  .OnDelete(DeleteBehavior.Cascade);
            // Restrict (no Cascade): borrar un ModifierGroup usado por productos debe fallar
            // explícito (ver ModifierService.DeleteGroupAsync), no desaparecer el vínculo en
            // silencio dejando el producto sin avisar a nadie.
            entity.HasOne(e => e.ModifierGroup)
                  .WithMany()
                  .HasForeignKey(e => e.ModifierGroupId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.ProductId, e.ModifierGroupId }).IsUnique();
        });

        // TimeBlock
        modelBuilder.Entity<TimeBlock>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.StartTime).HasMaxLength(5).IsRequired();
            entity.Property(e => e.EndTime).HasMaxLength(5).IsRequired();
            entity.Property(e => e.Reason).HasMaxLength(200);
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Staff)
                  .WithMany()
                  .HasForeignKey(e => e.StaffId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.Date });
        });

        // TeamMember
        modelBuilder.Entity<TeamMember>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired();
            entity.Property(e => e.HourlyRate).HasPrecision(18, 2);
            entity.Property(e => e.PinCode).HasMaxLength(6);
            entity.HasOne(e => e.Affiliate)
                  .WithMany(a => a.TeamMembers)
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // TimeEntry (ponche de entrada/salida)
        modelBuilder.Entity<TimeEntry>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.TeamMember)
                  .WithMany()
                  .HasForeignKey(e => e.TeamMemberId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // StaffTask (tareas asignadas)
        modelBuilder.Entity<StaffTask>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Title).IsRequired();
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            // SetNull (no Cascade): borrar a un empleado no debe borrar el historial de tareas
            // que se le asignaron, solo desvincularlas.
            entity.HasOne(e => e.TeamMember)
                  .WithMany()
                  .HasForeignKey(e => e.TeamMemberId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        // InventoryItem
        modelBuilder.Entity<InventoryItem>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.RequiresInstallation).HasDefaultValue(false);
            entity.HasOne<QualityPlan>().WithMany().HasForeignKey(e => e.DefaultQualityPlanId).OnDelete(DeleteBehavior.SetNull);
            entity.Property(e => e.Name).IsRequired();
            entity.Property(e => e.UnitPrice).HasPrecision(18, 2);
            entity.Property(e => e.CompareAtPrice).HasPrecision(18, 2);
            entity.Property(e => e.Quantity).HasPrecision(18, 3);
            entity.Property(e => e.MinStock).HasPrecision(18, 3);
            entity.Property(e => e.UnitCost).HasPrecision(18, 4);
            entity.Property(e => e.DescriptionEn).HasMaxLength(1000);
            entity.Property(e => e.Unit).HasMaxLength(20);
            entity.Property(e => e.Brand).HasMaxLength(120);
            entity.Property(e => e.WeightOz).HasPrecision(10, 2);
            entity.Property(e => e.LengthIn).HasPrecision(10, 2);
            entity.Property(e => e.WidthIn).HasPrecision(10, 2);
            entity.Property(e => e.HeightIn).HasPrecision(10, 2);
            entity.Property(e => e.Hazmat).HasMaxLength(30);
            entity.Property(e => e.ChokingWarning).HasMaxLength(30);
            entity.Property(e => e.VariantGroup).HasMaxLength(80);
            entity.Property(e => e.VariantLabel).HasMaxLength(60);
            // Filtro ?expiringBefore= de /inventory-items (alertas de vencimiento en Comunidad).
            entity.HasIndex(e => new { e.AffiliateId, e.ExpirationDate });
            entity.HasOne(e => e.Affiliate)
                  .WithMany(a => a.InventoryItems)
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.Property(e => e.PriceOnRequest).HasDefaultValue(false);
            entity.Property(e => e.TrackingMode).HasMaxLength(10).IsRequired().HasDefaultValue(InventoryTrackingModes.None);
            entity.ToTable(t => t.HasCheckConstraint("CK_InventoryItem_TrackingMode", "\"TrackingMode\" IN ('none', 'lot', 'serial')"));
        });

        modelBuilder.Entity<ProductDocument>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Kind).HasMaxLength(30).IsRequired();
            entity.Property(e => e.Name).HasMaxLength(200).IsRequired();
            entity.Property(e => e.NameEn).HasMaxLength(200);
            entity.Property(e => e.Url).HasMaxLength(1000).IsRequired();
            entity.HasOne(e => e.InventoryItem).WithMany(i => i.Documents).HasForeignKey(e => e.InventoryItemId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.InventoryItemId });
            entity.HasIndex(e => new { e.AffiliateId, e.ExpiresAt });
            entity.Property(e => e.AlertStage).HasDefaultValue((short)0);
        });

        // InventoryMovement
        modelBuilder.Entity<InventoryMovement>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Quantity).HasPrecision(18, 3);
            entity.Property(e => e.Reason).HasMaxLength(20);
            entity.HasOne(e => e.InventoryItem)
                  .WithMany(i => i.Movements)
                  .HasForeignKey(e => e.InventoryItemId)
                  .OnDelete(DeleteBehavior.Cascade);
            // Inventario por unidad: llaves de origen explícitas (nunca SourceType + SourceId). SetNull: borrar el origen
            // no debe tumbar el historial de existencia. A lo sumo una llave de origen por movimiento.
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.InventoryLot).WithMany().HasForeignKey(e => e.InventoryLotId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Asset).WithMany().HasForeignKey(e => e.AssetId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<Order>().WithMany().HasForeignKey(e => e.OrderId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<Invoice>().WithMany().HasForeignKey(e => e.InvoiceId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<Delivery>().WithMany().HasForeignKey(e => e.DeliveryId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<ComboServing>().WithMany().HasForeignKey(e => e.ComboServingId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<InventoryReceiptLine>().WithMany().HasForeignKey(e => e.ReceiptLineId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<WorkOrder>().WithMany().HasForeignKey(e => e.WorkOrderId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<AssetRental>().WithMany().HasForeignKey(e => e.AssetRentalId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<InventoryMovement>().WithMany().HasForeignKey(e => e.ReversesMovementId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => new { e.AffiliateId, e.CreatedAt });
            entity.ToTable(t => t.HasCheckConstraint("CK_InventoryMovement_OneSource",
                "num_nonnulls(\"OrderId\", \"InvoiceId\", \"DeliveryId\", \"ComboServingId\", \"ReceiptLineId\", \"WorkOrderId\", \"AssetRentalId\") <= 1"));
        });

        modelBuilder.Entity<Supplier>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Rnc).HasMaxLength(20);
            entity.Property(e => e.Phone).HasMaxLength(40);
            entity.Property(e => e.Email).HasMaxLength(200);
            entity.Property(e => e.Notes).HasMaxLength(1000);
            entity.HasOne(e => e.Affiliate).WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.Name });
        });

        modelBuilder.Entity<InventoryReceipt>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Reference).HasMaxLength(100);
            entity.Property(e => e.Notes).HasMaxLength(1000);
            entity.Property(e => e.Status).HasMaxLength(10).IsRequired();
            entity.HasOne(e => e.Affiliate).WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Supplier).WithMany().HasForeignKey(e => e.SupplierId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.AffiliateId, e.ReceivedAt });
            entity.ToTable(t => t.HasCheckConstraint("CK_InventoryReceipt_Status", "\"Status\" IN ('posted', 'voided')"));
        });

        modelBuilder.Entity<InventoryReceiptLine>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Quantity).HasPrecision(18, 3);
            entity.Property(e => e.UnitCost).HasPrecision(18, 4);
            entity.HasOne(e => e.Receipt).WithMany(r => r.Lines).HasForeignKey(e => e.ReceiptId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.InventoryItem).WithMany().HasForeignKey(e => e.InventoryItemId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.InventoryLot).WithMany().HasForeignKey(e => e.InventoryLotId).OnDelete(DeleteBehavior.Restrict);
            entity.ToTable(t => t.HasCheckConstraint("CK_InventoryReceiptLine_Quantity", "\"Quantity\" > 0"));
        });

        modelBuilder.Entity<InventoryLot>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.LotNumber).HasMaxLength(60).IsRequired();
            entity.Property(e => e.QuantityOnHand).HasPrecision(18, 3);
            entity.Property(e => e.Status).HasMaxLength(12).IsRequired();
            entity.Property(e => e.AlertStage).HasDefaultValue((short)0);
            entity.Property(e => e.Notes).HasMaxLength(1000);
            entity.HasOne(e => e.Affiliate).WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            // Restrict: un producto con lotes no se borra (se archiva), para no perder la trazabilidad.
            entity.HasOne(e => e.InventoryItem).WithMany().HasForeignKey(e => e.InventoryItemId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.InventoryItemId, e.LotNumber }).IsUnique();
            entity.HasIndex(e => new { e.AffiliateId, e.ExpiresAt });
            entity.ToTable(t =>
            {
                t.HasCheckConstraint("CK_InventoryLot_QuantityOnHand", "\"QuantityOnHand\" >= 0");
                t.HasCheckConstraint("CK_InventoryLot_Status", "\"Status\" IN ('available', 'quarantine', 'recalled')");
            });
        });

        modelBuilder.Entity<Asset>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.SerialNumber).HasMaxLength(80).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(12).IsRequired();
            entity.Property(e => e.Notes).HasMaxLength(1000);
            entity.HasOne(e => e.Affiliate).WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.InventoryItem).WithMany().HasForeignKey(e => e.InventoryItemId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.ReceiptLine).WithMany().HasForeignKey(e => e.ReceiptLineId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(e => e.Order).WithMany().HasForeignKey(e => e.OrderId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<Invoice>().WithMany().HasForeignKey(e => e.InvoiceId).OnDelete(DeleteBehavior.SetNull);
            entity.Property(e => e.Ownership).HasMaxLength(10).IsRequired().HasDefaultValue(AssetOwnerships.Own);
            entity.Property(e => e.LocationNote).HasMaxLength(200);
            entity.Property(e => e.HealthOverride).HasMaxLength(20);
            entity.HasOne(e => e.Customer).WithMany().HasForeignKey(e => e.CustomerId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(e => e.CustomerSite).WithMany().HasForeignKey(e => e.CustomerSiteId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<TeamMember>().WithMany().HasForeignKey(e => e.ResponsibleTeamMemberId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<QualityPlan>().WithMany().HasForeignKey(e => e.QualityPlanId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => new { e.InventoryItemId, e.SerialNumber }).IsUnique();
            entity.HasIndex(e => new { e.AffiliateId, e.Status });
            entity.HasIndex(e => new { e.AffiliateId, e.CustomerId });
            entity.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Asset_Status",
                    "\"Status\" IN ('in_stock', 'allocated', 'sold', 'rented', 'returned', 'retired')");
                t.HasCheckConstraint("CK_Asset_Ownership", "\"Ownership\" IN ('own', 'customer', 'rented')");
                t.HasCheckConstraint("CK_Asset_HealthOverride", "\"HealthOverride\" IS NULL OR \"HealthOverride\" IN ('out_of_service')");
            });
        });

        // Equipos (E1): sedes del cliente y bitácora del equipo.
        modelBuilder.Entity<CustomerSite>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(120).IsRequired();
            entity.Property(e => e.Address).HasMaxLength(300);
            entity.Property(e => e.GpsLat).HasPrecision(9, 6);
            entity.Property(e => e.GpsLng).HasPrecision(9, 6);
            entity.Property(e => e.ContactName).HasMaxLength(120);
            entity.Property(e => e.ContactPhone).HasMaxLength(40);
            entity.Property(e => e.Notes).HasMaxLength(1000);
            entity.HasOne(e => e.Affiliate).WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Customer).WithMany().HasForeignKey(e => e.CustomerId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.CustomerId, e.Name }).IsUnique();
            entity.HasIndex(e => e.AffiliateId);
        });

        modelBuilder.Entity<AssetEvent>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Type).HasMaxLength(12).IsRequired();
            entity.Property(e => e.Notes).HasMaxLength(1000);
            entity.Property(e => e.CreatedBy).HasMaxLength(100);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Asset).WithMany().HasForeignKey(e => e.AssetId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Customer>().WithMany().HasForeignKey(e => e.CustomerId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<CustomerSite>().WithMany().HasForeignKey(e => e.CustomerSiteId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<Order>().WithMany().HasForeignKey(e => e.OrderId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<Invoice>().WithMany().HasForeignKey(e => e.InvoiceId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<WorkOrder>().WithMany().HasForeignKey(e => e.WorkOrderId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<AssetRental>().WithMany().HasForeignKey(e => e.AssetRentalId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<Delivery>().WithMany().HasForeignKey(e => e.DeliveryId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => new { e.AssetId, e.OccurredAt });
            entity.ToTable(t =>
            {
                t.HasCheckConstraint("CK_AssetEvent_Type",
                    "\"Type\" IN ('received', 'sold', 'returned', 'assigned', 'moved', 'installed', 'retired', 'note', 'serviced', 'rented', 'delivered')");
                t.HasCheckConstraint("CK_AssetEvent_OneSource", "num_nonnulls(\"OrderId\", \"InvoiceId\", \"WorkOrderId\", \"AssetRentalId\", \"DeliveryId\") <= 1");
            });
        });

        // Calidad genérica (Equipos E2): planes, parámetros, inspecciones y lecturas. El sujeto de la inspección va por
        // llave explícita, como mucho una (ninguna = el negocio). Los sujetos borrados se llevan sus inspecciones.
        modelBuilder.Entity<QualityPlan>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(120).IsRequired();
            entity.Property(e => e.NameEn).HasMaxLength(120);
            entity.Property(e => e.Description).HasMaxLength(1000);
            entity.Property(e => e.IsActive).HasDefaultValue(true);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.InventoryItem).WithMany().HasForeignKey(e => e.InventoryItemId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => new { e.AffiliateId, e.IsActive });
            entity.ToTable(t => t.HasCheckConstraint("CK_QualityPlan_Interval", "\"IntervalDays\" IS NULL OR \"IntervalDays\" BETWEEN 1 AND 3650"));
        });
        modelBuilder.Entity<QualityParameter>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(120).IsRequired();
            entity.Property(e => e.NameEn).HasMaxLength(120);
            entity.Property(e => e.Unit).HasMaxLength(30);
            entity.Property(e => e.Kind).HasMaxLength(10).HasDefaultValue(QualityParameterKinds.Number);
            entity.Property(e => e.Min).HasPrecision(18, 4);
            entity.Property(e => e.Max).HasPrecision(18, 4);
            entity.Property(e => e.IsRequired).HasDefaultValue(true);
            entity.Property(e => e.IsActive).HasDefaultValue(true);
            entity.HasOne(e => e.QualityPlan).WithMany(p => p.Parameters).HasForeignKey(e => e.QualityPlanId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.QualityPlanId, e.SortOrder });
            entity.ToTable(t => t.HasCheckConstraint("CK_QualityParameter_Kind", "\"Kind\" IN ('number', 'check')"));
        });
        modelBuilder.Entity<QualityInspection>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Result).HasMaxLength(15).IsRequired();
            entity.Property(e => e.CertificateUrl).HasMaxLength(500);
            entity.Property(e => e.Notes).HasMaxLength(2000);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.QualityPlan).WithMany().HasForeignKey(e => e.QualityPlanId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(e => e.Asset).WithMany().HasForeignKey(e => e.AssetId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Vehicle>().WithMany().HasForeignKey(e => e.VehicleId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<InventoryLot>().WithMany().HasForeignKey(e => e.InventoryLotId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<TeamMember>().WithMany().HasForeignKey(e => e.DoneByTeamMemberId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<WorkOrder>().WithMany().HasForeignKey(e => e.WorkOrderId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => e.WorkOrderId);
            entity.HasIndex(e => new { e.AffiliateId, e.InspectedAt });
            entity.HasIndex(e => new { e.AssetId, e.InspectedAt });
            entity.HasIndex(e => new { e.VehicleId, e.InspectedAt });
            entity.HasIndex(e => e.InventoryLotId);
            entity.ToTable(t =>
            {
                t.HasCheckConstraint("CK_QualityInspection_Result", "\"Result\" IN ('pass', 'fail', 'observations')");
                t.HasCheckConstraint("CK_QualityInspection_OneSubject", "num_nonnulls(\"AssetId\", \"VehicleId\", \"InventoryLotId\") <= 1");
            });
        });
        modelBuilder.Entity<QualityReading>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.NumericValue).HasPrecision(18, 4);
            entity.HasOne<QualityInspection>().WithMany(i => i.Readings).HasForeignKey(e => e.QualityInspectionId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.QualityParameter).WithMany().HasForeignKey(e => e.QualityParameterId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.QualityInspectionId, e.QualityParameterId }).IsUnique();
        });

        // Órdenes de servicio (Equipos E3). Una sola instalación o preventiva abierta por equipo: el aviso diario puede
        // correr cada hora y dos procesos a la vez sin duplicar (índice único filtrado).
        modelBuilder.Entity<WorkOrder>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Type).HasMaxLength(15).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(15).IsRequired();
            entity.Property(e => e.Title).HasMaxLength(200);
            entity.Property(e => e.Description).HasMaxLength(2000);
            entity.Property(e => e.CancelReason).HasMaxLength(300);
            entity.Property(e => e.SignedByName).HasMaxLength(120);
            entity.Property(e => e.SignatureUrl).HasMaxLength(500);
            entity.Property(e => e.PhotosJson).HasMaxLength(6000);
            entity.Property(e => e.ResolutionNotes).HasMaxLength(2000);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Asset).WithMany().HasForeignKey(e => e.AssetId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(e => e.Customer).WithMany().HasForeignKey(e => e.CustomerId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(e => e.CustomerSite).WithMany().HasForeignKey(e => e.CustomerSiteId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(e => e.QualityPlan).WithMany().HasForeignKey(e => e.QualityPlanId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<AssetRental>().WithMany().HasForeignKey(e => e.AssetRentalId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<TeamMember>().WithMany().HasForeignKey(e => e.AssignedTeamMemberId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<TeamMember>().WithMany().HasForeignKey(e => e.DoneByTeamMemberId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => new { e.AffiliateId, e.Status });
            entity.HasIndex(e => new { e.AssignedTeamMemberId, e.Status });
            entity.HasIndex(e => new { e.AssetId, e.Type }).IsUnique()
                .HasFilter("\"Type\" IN ('installation', 'preventive') AND \"Status\" IN ('unassigned', 'assigned', 'in_progress')")
                .HasDatabaseName("IX_WorkOrders_OneOpenPerAsset");
            entity.ToTable(t =>
            {
                t.HasCheckConstraint("CK_WorkOrder_Type", "\"Type\" IN ('installation', 'preventive', 'corrective', 'inspection', 'removal', 'delivery')");
                t.HasCheckConstraint("CK_WorkOrder_Status", "\"Status\" IN ('unassigned', 'assigned', 'in_progress', 'done', 'canceled')");
            });
        });
        modelBuilder.Entity<WorkOrderPart>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Quantity).HasPrecision(18, 3);
            entity.Property(e => e.Notes).HasMaxLength(300);
            entity.HasOne<WorkOrder>().WithMany(w => w.Parts).HasForeignKey(e => e.WorkOrderId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.InventoryItem).WithMany().HasForeignKey(e => e.InventoryItemId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<InventoryLot>().WithMany().HasForeignKey(e => e.InventoryLotId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => e.WorkOrderId);
            entity.ToTable(t => t.HasCheckConstraint("CK_WorkOrderPart_Quantity", "\"Quantity\" > 0"));
        });

        // Rentas de equipos (Equipos E4): un periodo se cobra una sola vez (índice único por renta y periodo) y un equipo
        // tiene como mucho una renta activa (índice único filtrado).
        modelBuilder.Entity<AssetRental>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Rate).HasPrecision(18, 2);
            entity.Property(e => e.Deposit).HasPrecision(18, 2);
            entity.Property(e => e.DepositReturned).HasPrecision(18, 2);
            entity.Property(e => e.Cycle).HasMaxLength(10).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(10).IsRequired();
            entity.Property(e => e.Notes).HasMaxLength(1000);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Asset).WithMany().HasForeignKey(e => e.AssetId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Customer).WithMany().HasForeignKey(e => e.CustomerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.CustomerSite).WithMany().HasForeignKey(e => e.CustomerSiteId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => new { e.AffiliateId, e.Status });
            entity.HasIndex(e => e.AssetId).IsUnique().HasFilter("\"Status\" = 'active'").HasDatabaseName("IX_AssetRentals_OneActivePerAsset");
            entity.ToTable(t =>
            {
                t.HasCheckConstraint("CK_AssetRental_Cycle", "\"Cycle\" IN ('weekly', 'monthly')");
                t.HasCheckConstraint("CK_AssetRental_Status", "\"Status\" IN ('active', 'ended', 'canceled')");
                t.HasCheckConstraint("CK_AssetRental_Amounts", "\"Rate\" > 0 AND \"Deposit\" >= 0 AND (\"DepositReturned\" IS NULL OR \"DepositReturned\" >= 0)");
            });
        });
        modelBuilder.Entity<AssetRentalCharge>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Amount).HasPrecision(18, 2);
            entity.HasOne<AssetRental>().WithMany(r => r.Charges).HasForeignKey(e => e.AssetRentalId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Invoice>().WithMany().HasForeignKey(e => e.InvoiceId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => new { e.AssetRentalId, e.PeriodStart }).IsUnique();
            entity.HasIndex(e => e.InvoiceId);
        });

        // ── MaalCa Comunidad (Fase 1): Recipe / RecipeIngredient / Combo / ComboServing ──
        modelBuilder.Entity<Recipe>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
            entity.Property(e => e.CostPerServing).HasPrecision(18, 4);
            entity.HasIndex(e => e.AffiliateId);
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RecipeIngredient>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.QuantityRequired).HasPrecision(18, 3);
            entity.HasOne(e => e.Recipe)
                  .WithMany(r => r.Ingredients)
                  .HasForeignKey(e => e.RecipeId)
                  .OnDelete(DeleteBehavior.Cascade);
            // Restrict, igual que ProductIngredient: borrar un insumo en uso debe fallar explícito
            // (ver InventoryService/CommunityService delete), no dejar la receta corta en silencio.
            entity.HasOne(e => e.InventoryItem)
                  .WithMany()
                  .HasForeignKey(e => e.InventoryItemId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.RecipeId, e.InventoryItemId }).IsUnique();
        });

        modelBuilder.Entity<Combo>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
            entity.Property(e => e.CostPerPlate).HasPrecision(18, 4);
            entity.HasIndex(e => e.AffiliateId);
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ComboRecipe>(entity =>
        {
            entity.HasKey(e => new { e.ComboId, e.RecipeId });
            entity.HasOne(e => e.Combo)
                  .WithMany(c => c.Recipes)
                  .HasForeignKey(e => e.ComboId)
                  .OnDelete(DeleteBehavior.Cascade);
            // Restrict: una Recipe en uso por un combo no se borra en silencio (ver CommunityService).
            entity.HasOne(e => e.Recipe)
                  .WithMany()
                  .HasForeignKey(e => e.RecipeId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ComboServing>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ComboName).IsRequired().HasMaxLength(200);
            entity.Property(e => e.CostPerPlate).HasPrecision(18, 4);
            // community-metrics suma por afiliado + rango de fecha.
            entity.HasIndex(e => new { e.AffiliateId, e.ServedAt });
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Combo)
                  .WithMany()
                  .HasForeignKey(e => e.ComboId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        // QueueEntry
        modelBuilder.Entity<QueueEntry>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.DisplayName).IsRequired();
            entity.HasOne(e => e.Affiliate)
                  .WithMany(a => a.QueueEntries)
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Service)
                  .WithMany()
                  .HasForeignKey(e => e.ServiceId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(e => e.AssignedTo)
                  .WithMany()
                  .HasForeignKey(e => e.AssignedToId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(e => e.Customer)
                  .WithMany()
                  .HasForeignKey(e => e.CustomerId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        // Product
        modelBuilder.Entity<Product>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired();
            entity.Property(e => e.Price).HasPrecision(18, 2);
            entity.Property(e => e.CompareAtPrice).HasPrecision(18, 2);
            entity.Property(e => e.DescriptionEn).HasMaxLength(1000);
            entity.Property(e => e.Periods).HasMaxLength(100);
            entity.Property(e => e.WeekDays).HasMaxLength(100);
            entity.Property(e => e.Flags).HasMaxLength(200);
            entity.Property(e => e.VideoUrl).HasMaxLength(500);
            entity.HasOne(e => e.Affiliate)
                  .WithMany(a => a.Products)
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // Invoice
        modelBuilder.Entity<Invoice>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.InvoiceNumber).IsRequired();
            entity.Property(e => e.Total).HasPrecision(18, 2);
            entity.HasOne(e => e.Affiliate)
                  .WithMany(a => a.Invoices)
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Customer)
                  .WithMany()
                  .HasForeignKey(e => e.CustomerId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        // ReceivablesSettings -- antigüedad de saldos e impuesto de las facturas de reparto (uno por negocio)
        modelBuilder.Entity<ReceivablesSettings>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.AgingBasis).HasMaxLength(10);
            entity.Property(e => e.TaxMode).HasMaxLength(10);
            entity.Property(e => e.TaxRate).HasPrecision(6, 3);
            entity.Property(e => e.TaxLabel).HasMaxLength(20);
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.AffiliateId).IsUnique();
        });

        // Expense -- gastos del negocio para la utilidad mensual (Nueva Era, Fase 3)
        modelBuilder.Entity<Expense>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Category).HasMaxLength(30);
            entity.Property(e => e.Description).HasMaxLength(200);
            entity.Property(e => e.Amount).HasPrecision(18, 2);
            entity.Property(e => e.Recurrence).HasMaxLength(10);
            entity.Property(e => e.Vendor).HasMaxLength(120);
            entity.Property(e => e.PaymentMethod).HasMaxLength(10);
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.ExpenseDate });
            entity.HasIndex(e => e.SourceExpenseId);
            entity.HasOne<Vehicle>().WithMany().HasForeignKey(e => e.VehicleId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<DeliveryRoute>().WithMany().HasForeignKey(e => e.RouteId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => e.RouteId);
            entity.HasIndex(e => e.VehicleId);
        });

        // WaterQualityTest / WaterMaintenanceLog -- calidad del agua: análisis de laboratorio y mantenimiento (Nueva Era)
        modelBuilder.Entity<WaterQualityTest>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.LabName).HasMaxLength(150);
            entity.Property(e => e.TestType).HasMaxLength(20);
            entity.Property(e => e.Sample).HasMaxLength(200);
            entity.Property(e => e.Result).HasMaxLength(20);
            entity.Property(e => e.CertificateUrl).HasMaxLength(500);
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.TestDate });
        });

        modelBuilder.Entity<WaterMaintenanceLog>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Kind).HasMaxLength(20);
            entity.Property(e => e.Description).HasMaxLength(300);
            entity.Property(e => e.PerformedBy).HasMaxLength(120);
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.LogDate });
        });

        // Contract -- contrato recurrente de un cliente (Nueva Era, Fase 1)
        modelBuilder.Entity<Contract>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.DeliveryFrequency).HasMaxLength(20);
            entity.Property(e => e.BillingCycle).HasMaxLength(20);
            entity.Property(e => e.ContractNumber).HasMaxLength(20);
            entity.Property(e => e.AcceptedByName).HasMaxLength(160);
            entity.Property(e => e.AcceptedByEmail).HasMaxLength(256);
            entity.Property(e => e.AcceptedDocumentHash).HasMaxLength(64);
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Customer)
                  .WithMany()
                  .HasForeignKey(e => e.CustomerId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.AffiliateId, e.CustomerId });
            entity.HasIndex(e => new { e.AffiliateId, e.ContractNumber })
                  .IsUnique()
                  .HasFilter("\"ContractNumber\" IS NOT NULL");
        });

        modelBuilder.Entity<ContractTemplate>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Title).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Body).IsRequired();
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.AffiliateId).IsUnique();
        });

        // Payment -- libro de pagos/abonos (saldo vivo = facturas - pagos)
        modelBuilder.Entity<Payment>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Amount).HasPrecision(18, 2);
            entity.Property(e => e.Method).HasMaxLength(20);
            entity.Property(e => e.IdempotencyKey).HasMaxLength(100);
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Customer)
                  .WithMany()
                  .HasForeignKey(e => e.CustomerId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Invoice)
                  .WithMany()
                  .HasForeignKey(e => e.InvoiceId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.AffiliateId, e.CustomerId });
            entity.HasIndex(e => new { e.AffiliateId, e.IdempotencyKey })
                  .IsUnique()
                  .HasFilter("\"IdempotencyKey\" IS NOT NULL");
        });

        modelBuilder.Entity<ContainerType>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(100).IsRequired();
            entity.Property(e => e.CapacityLiters).HasPrecision(8, 2);
            entity.Property(e => e.Deposit).HasPrecision(18, 2);
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.Name });
        });

        modelBuilder.Entity<Anaquel>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.QrCode).HasMaxLength(64).IsRequired();
            entity.Property(e => e.Label).HasMaxLength(50);
            entity.Property(e => e.Location).HasMaxLength(200);
            entity.Property(e => e.Status).HasMaxLength(30);
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Customer)
                  .WithMany()
                  .HasForeignKey(e => e.CustomerId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => e.QrCode).IsUnique();
            entity.HasIndex(e => new { e.AffiliateId, e.CustomerId });
        });

        modelBuilder.Entity<ContainerMovement>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Type).HasMaxLength(20);
            entity.Property(e => e.RegisteredBy).HasMaxLength(100);
            entity.Property(e => e.IdempotencyKey).HasMaxLength(100);
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Customer)
                  .WithMany()
                  .HasForeignKey(e => e.CustomerId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.ContainerType)
                  .WithMany()
                  .HasForeignKey(e => e.ContainerTypeId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Anaquel)
                  .WithMany()
                  .HasForeignKey(e => e.AnaquelId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.AffiliateId, e.CustomerId, e.ContainerTypeId });
            entity.HasIndex(e => new { e.AffiliateId, e.IdempotencyKey })
                  .IsUnique()
                  .HasFilter("\"IdempotencyKey\" IS NOT NULL");
        });

        modelBuilder.Entity<Vehicle>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Plate).HasMaxLength(20).IsRequired();
            entity.Property(e => e.Name).HasMaxLength(100);
            entity.Property(e => e.Status).HasMaxLength(20);
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.Plate });
            entity.HasOne<TeamMember>().WithMany().HasForeignKey(e => e.DriverId).OnDelete(DeleteBehavior.SetNull);
            entity.Property(e => e.OdometerUnit).HasMaxLength(4).HasDefaultValue(OdometerUnits.Km);
            entity.Property(e => e.Odometer).HasPrecision(12, 1);
            entity.Property(e => e.CostPerDistance).HasPrecision(12, 4);
            entity.ToTable(t => t.HasCheckConstraint("CK_Vehicle_OdometerUnit", "\"OdometerUnit\" IN ('km', 'mi')"));
            entity.HasOne<QualityPlan>().WithMany().HasForeignKey(e => e.InspectionPlanId).OnDelete(DeleteBehavior.SetNull);
        });

        // Habilidades del equipo y lo que pide cada cliente (R3 de Rutas y flota), llave con llave.
        modelBuilder.Entity<Skill>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(80).IsRequired();
            entity.Property(e => e.NameEn).HasMaxLength(80);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.Name }).IsUnique();
        });
        // Transportistas y envíos por pedido (R4 de Rutas y flota).
        modelBuilder.Entity<Carrier>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(60).IsRequired();
            entity.Property(e => e.TrackingUrlTemplate).HasMaxLength(300);
            entity.Property(e => e.Phone).HasMaxLength(30);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.Name }).IsUnique();
        });
        modelBuilder.Entity<Shipment>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.TrackingNumber).HasMaxLength(80).IsRequired();
            entity.Property(e => e.Cost).HasPrecision(18, 2);
            entity.Property(e => e.Status).HasMaxLength(12).IsRequired();
            entity.Property(e => e.Notes).HasMaxLength(500);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Order).WithMany().HasForeignKey(e => e.OrderId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Carrier).WithMany().HasForeignKey(e => e.CarrierId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => e.OrderId);
            entity.HasIndex(e => new { e.AffiliateId, e.ShippedAt });
            entity.HasIndex(e => new { e.CarrierId, e.TrackingNumber });
            entity.ToTable(t => t.HasCheckConstraint("CK_Shipment_Status", "\"Status\" IN ('shipped', 'delivered', 'returned')"));
        });

        modelBuilder.Entity<TeamMemberSkill>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.TeamMember).WithMany().HasForeignKey(e => e.TeamMemberId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Skill).WithMany().HasForeignKey(e => e.SkillId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.TeamMemberId, e.SkillId }).IsUnique();
            entity.HasIndex(e => new { e.AffiliateId, e.SkillId });
        });
        modelBuilder.Entity<CustomerRequirement>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Customer).WithMany().HasForeignKey(e => e.CustomerId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.CustomerSite).WithMany().HasForeignKey(e => e.CustomerSiteId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Skill).WithMany().HasForeignKey(e => e.SkillId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.CustomerId, e.CustomerSiteId, e.SkillId }).IsUnique().AreNullsDistinct(false);
        });

        // FuelEntry -- carga de combustible; su gasto vive en Expenses (ExpenseId), una sola fuente.
        modelBuilder.Entity<FuelEntry>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Quantity).HasPrecision(12, 3);
            entity.Property(e => e.Unit).HasMaxLength(4).IsRequired();
            entity.Property(e => e.TotalCost).HasPrecision(18, 2);
            entity.Property(e => e.Odometer).HasPrecision(12, 1);
            entity.Property(e => e.ReceiptUrl).HasMaxLength(500);
            entity.Property(e => e.Notes).HasMaxLength(500);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Vehicle).WithMany().HasForeignKey(e => e.VehicleId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Route).WithMany().HasForeignKey(e => e.RouteId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(e => e.TeamMember).WithMany().HasForeignKey(e => e.TeamMemberId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(e => e.Expense).WithMany().HasForeignKey(e => e.ExpenseId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => new { e.AffiliateId, e.FilledAt });
            entity.HasIndex(e => e.RouteId);
            entity.HasIndex(e => e.VehicleId);
            entity.HasIndex(e => e.ExpenseId).IsUnique().HasFilter("\"ExpenseId\" IS NOT NULL");
            entity.ToTable(t => t.HasCheckConstraint("CK_FuelEntry_Unit", "\"Unit\" IN ('l', 'gal')"));
        });

        modelBuilder.Entity<DeliveryRoute>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(100).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(20);
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Vehicle)
                  .WithMany()
                  .HasForeignKey(e => e.VehicleId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.AffiliateId, e.RouteDate });
            // Una sola ruta por plantilla y día (la generación automática es idempotente aunque dos peticiones coincidan).
            entity.HasIndex(e => new { e.TemplateId, e.RouteDate })
                  .IsUnique()
                  .HasFilter("\"TemplateId\" IS NOT NULL");
            entity.Property(e => e.PublicCode).HasMaxLength(40);
            entity.Property(e => e.AcceptsPublicRequests).HasDefaultValue(false);
            entity.HasOne(e => e.PickupZone)
                  .WithMany()
                  .HasForeignKey(e => e.PickupZoneId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.AffiliateId, e.PublicCode })
                  .IsUnique()
                  .HasFilter("\"PublicCode\" IS NOT NULL");
            entity.HasOne<TeamMember>().WithMany().HasForeignKey(e => e.DriverId).OnDelete(DeleteBehavior.SetNull);
            entity.Property(e => e.OdometerStart).HasPrecision(12, 1);
            entity.Property(e => e.OdometerEnd).HasPrecision(12, 1);
            entity.HasOne<QualityInspection>().WithMany().HasForeignKey(e => e.PreDepartureInspectionId).OnDelete(DeleteBehavior.SetNull);
        });

        // RouteCrewMember -- quién va en la ruta (chofer, técnico, ayudante), llave con llave.
        modelBuilder.Entity<RouteCrewMember>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Role).HasMaxLength(20).IsRequired();
            entity.HasOne(e => e.Route).WithMany(r => r.Crew).HasForeignKey(e => e.RouteId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.TeamMember).WithMany().HasForeignKey(e => e.TeamMemberId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.RouteId, e.TeamMemberId }).IsUnique();
            entity.HasIndex(e => new { e.AffiliateId, e.TeamMemberId });
            entity.ToTable(t => t.HasCheckConstraint("CK_RouteCrewMember_Role", "\"Role\" IN ('driver', 'technician', 'helper')"));
        });

        // RouteTemplate -- ruta fija que genera una DeliveryRoute cada día marcado.
        modelBuilder.Entity<RouteTemplate>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(100).IsRequired();
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Vehicle)
                  .WithMany()
                  .HasForeignKey(e => e.VehicleId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => e.AffiliateId);
            entity.HasOne<TeamMember>().WithMany().HasForeignKey(e => e.DriverId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<RouteTemplateStop>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasOne(e => e.Template)
                  .WithMany(t => t.Stops)
                  .HasForeignKey(e => e.TemplateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Customer)
                  .WithMany()
                  .HasForeignKey(e => e.CustomerId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.TemplateId, e.SortOrder });
        });

        // VehiclePosition -- última ubicación conocida de una ruta en curso (modo camión). Una fila por ruta, se sobrescribe.
        modelBuilder.Entity<VehiclePosition>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Lat).HasPrecision(9, 6);
            entity.Property(e => e.Lng).HasPrecision(9, 6);
            entity.HasIndex(e => e.RouteId).IsUnique();
            entity.HasIndex(e => e.AffiliateId);
        });

        modelBuilder.Entity<RouteStop>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Status).HasMaxLength(20);
            entity.Property(e => e.ArrivalLat).HasPrecision(9, 6);
            entity.Property(e => e.ArrivalLng).HasPrecision(9, 6);
            entity.HasOne(e => e.Route)
                  .WithMany(r => r.Stops)
                  .HasForeignKey(e => e.RouteId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Customer)
                  .WithMany()
                  .HasForeignKey(e => e.CustomerId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.RouteId, e.SortOrder });
            entity.HasIndex(e => new { e.AffiliateId, e.CustomerId });
            entity.Property(e => e.Kind).HasMaxLength(20).HasDefaultValue(RouteStopKinds.Delivery);
            entity.HasOne(e => e.PickupRequest)
                  .WithMany()
                  .HasForeignKey(e => e.PickupRequestId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Order).WithMany().HasForeignKey(e => e.OrderId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(e => e.WorkOrder).WithMany().HasForeignKey(e => e.WorkOrderId).OnDelete(DeleteBehavior.Cascade);
            // Un pedido o una orden de servicio, en una sola parada pendiente a la vez (no se rutea dos veces).
            entity.HasIndex(e => e.OrderId).IsUnique().HasFilter("\"OrderId\" IS NOT NULL AND \"Status\" = 'pending'")
                  .HasDatabaseName("IX_RouteStops_OrderId_Pending");
            entity.HasIndex(e => e.WorkOrderId).IsUnique().HasFilter("\"WorkOrderId\" IS NOT NULL AND \"Status\" = 'pending'")
                  .HasDatabaseName("IX_RouteStops_WorkOrderId_Pending");
            // Lo que ya pasaba sigue pasando: entrega con cliente (pedido opcional), recogida con su solicitud; y ahora
            // servicio con su orden y su cliente.
            entity.ToTable(t => t.HasCheckConstraint("CK_RouteStop_KindSubject",
                "(\"Kind\" = 'delivery' AND \"CustomerId\" IS NOT NULL AND \"PickupRequestId\" IS NULL AND \"WorkOrderId\" IS NULL) OR "
                + "(\"Kind\" = 'pickup' AND \"PickupRequestId\" IS NOT NULL AND \"CustomerId\" IS NULL AND \"OrderId\" IS NULL AND \"WorkOrderId\" IS NULL) OR "
                + "(\"Kind\" = 'service' AND \"WorkOrderId\" IS NOT NULL AND \"CustomerId\" IS NOT NULL AND \"PickupRequestId\" IS NULL AND \"OrderId\" IS NULL)"));
        });

        modelBuilder.Entity<RouteStopLine>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Description).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Quantity).HasPrecision(18, 2);
            entity.Property(e => e.Notes).HasMaxLength(500);
            entity.HasOne(e => e.RouteStop)
                  .WithMany(s => s.PlannedLines)
                  .HasForeignKey(e => e.RouteStopId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.RouteStopId, e.SortOrder });
        });

        modelBuilder.Entity<Delivery>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ReceivedBy).HasMaxLength(100);
            entity.Property(e => e.RegisteredBy).HasMaxLength(100);
            entity.Property(e => e.IdempotencyKey).HasMaxLength(100);
            entity.Property(e => e.PaymentMethod).HasMaxLength(20);
            entity.Property(e => e.PaymentAmount).HasPrecision(18, 2);
            entity.Property(e => e.Surcharge).HasPrecision(18, 2);
            entity.Property(e => e.PaymentReference).HasMaxLength(100);
            entity.Property(e => e.PaymentProofPath).HasMaxLength(500);
            entity.Property(e => e.SignedByName).HasMaxLength(120);
            entity.Property(e => e.SignatureUrl).HasMaxLength(500);
            entity.HasOne(e => e.PaymentConfirmedByMap).WithMany().HasForeignKey(e => e.PaymentConfirmedByMapId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(e => e.RouteStop)
                  .WithMany()
                  .HasForeignKey(e => e.RouteStopId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Customer)
                  .WithMany()
                  .HasForeignKey(e => e.CustomerId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.AffiliateId, e.CustomerId });
            entity.HasIndex(e => e.RouteStopId);
            entity.HasIndex(e => new { e.AffiliateId, e.IdempotencyKey })
                  .IsUnique()
                  .HasFilter("\"IdempotencyKey\" IS NOT NULL");
        });

        modelBuilder.Entity<DeliveryItem>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Description).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Quantity).HasPrecision(18, 2);
            entity.Property(e => e.UnitPrice).HasPrecision(18, 2);
            entity.HasOne(e => e.Delivery)
                  .WithMany(d => d.Items)
                  .HasForeignKey(e => e.DeliveryId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.CargoRate)
                  .WithMany()
                  .HasForeignKey(e => e.CargoRateId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.PickupRequestLine)
                  .WithMany()
                  .HasForeignKey(e => e.PickupRequestLineId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Asset).WithMany().HasForeignKey(e => e.AssetId).OnDelete(DeleteBehavior.SetNull);
        });

        // ── Embarques (etapa 1) ──────────────────────────────────────────────
        modelBuilder.Entity<ServiceZone>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(120);
            entity.Property(e => e.NameEn).HasMaxLength(120);
            entity.Property(e => e.Purpose).IsRequired().HasMaxLength(20);
            entity.HasOne(e => e.Affiliate).WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.Purpose, e.SortOrder });
        });

        modelBuilder.Entity<CargoRate>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(120);
            entity.Property(e => e.NameEn).HasMaxLength(120);
            entity.Property(e => e.Unit).IsRequired().HasMaxLength(20);
            entity.Property(e => e.Price).HasPrecision(18, 2);
            entity.Property(e => e.RegisteredPrice).HasPrecision(18, 2);
            entity.Property(e => e.PromoNote).HasMaxLength(300);
            entity.Property(e => e.PromoNoteEn).HasMaxLength(300);
            entity.HasOne(e => e.Affiliate).WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.DestinationZone).WithMany().HasForeignKey(e => e.DestinationZoneId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.AffiliateId, e.SortOrder });
        });

        modelBuilder.Entity<PickupRequest>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Channel).IsRequired().HasMaxLength(20);
            entity.Property(e => e.Status).IsRequired().HasMaxLength(20);
            entity.Property(e => e.SenderName).IsRequired().HasMaxLength(120);
            entity.Property(e => e.SenderPhone).IsRequired().HasMaxLength(30);
            entity.Property(e => e.SenderEmail).HasMaxLength(200);
            entity.Property(e => e.SenderAddress).IsRequired().HasMaxLength(300);
            entity.Property(e => e.RecipientName).IsRequired().HasMaxLength(120);
            entity.Property(e => e.RecipientPhone).HasMaxLength(30);
            entity.Property(e => e.RecipientIdNumber).HasMaxLength(30);
            entity.Property(e => e.EstimatedTotal).HasPrecision(18, 2);
            entity.Property(e => e.PhotoPath).HasMaxLength(500);
            entity.Property(e => e.ClaimTokenHash).HasMaxLength(64);
            entity.Property(e => e.IdempotencyKey).HasMaxLength(100);
            entity.HasOne(e => e.Affiliate).WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            // Borrar la ruta devuelve sus solicitudes al grupo sin ruta.
            entity.HasOne(e => e.DeliveryRoute).WithMany().HasForeignKey(e => e.DeliveryRouteId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(e => e.PickupZone).WithMany().HasForeignKey(e => e.PickupZoneId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.DestinationZone).WithMany().HasForeignKey(e => e.DestinationZoneId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Customer).WithMany().HasForeignKey(e => e.CustomerId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(e => e.CreatedByMap).WithMany().HasForeignKey(e => e.CreatedByMapId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => new { e.AffiliateId, e.Code }).IsUnique();
            entity.HasIndex(e => new { e.AffiliateId, e.Status, e.CreatedAt });
            entity.HasIndex(e => e.ClaimTokenHash).IsUnique().HasFilter("\"ClaimTokenHash\" IS NOT NULL");
            entity.HasIndex(e => new { e.AffiliateId, e.IdempotencyKey })
                  .IsUnique()
                  .HasFilter("\"IdempotencyKey\" IS NOT NULL");
        });

        modelBuilder.Entity<PickupRequestLine>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Description).IsRequired().HasMaxLength(200);
            entity.Property(e => e.DeclaredQty).HasPrecision(18, 2);
            entity.Property(e => e.EstimatedUnitPrice).HasPrecision(18, 2);
            entity.HasOne(e => e.PickupRequest).WithMany(r => r.Lines).HasForeignKey(e => e.PickupRequestId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.CargoRate).WithMany().HasForeignKey(e => e.CargoRateId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.PickupRequestId, e.SortOrder });
        });

        modelBuilder.Entity<ShipmentPiece>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Code).IsRequired().HasMaxLength(30);
            entity.Property(e => e.Status).IsRequired().HasMaxLength(20);
            entity.HasOne(e => e.PickupRequest).WithMany().HasForeignKey(e => e.PickupRequestId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.DeliveryItem).WithMany().HasForeignKey(e => e.DeliveryItemId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.AffiliateId, e.Code }).IsUnique();
        });

        modelBuilder.Entity<TrackingLink>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Token).IsRequired().HasMaxLength(64);
            entity.HasOne(e => e.Affiliate).WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.PickupRequest).WithMany().HasForeignKey(e => e.PickupRequestId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.Token).IsUnique();
            entity.HasIndex(e => e.PickupRequestId).IsUnique();
            // Al sumar otro sujeto (Shipment, etapa 2) se agrega su FK a la lista.
            entity.ToTable(t => t.HasCheckConstraint("CK_TrackingLink_OneSubject", "num_nonnulls(\"PickupRequestId\") = 1"));
        });

        modelBuilder.Entity<NotificationSubscription>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Channel).IsRequired().HasMaxLength(20);
            entity.Property(e => e.Endpoint).HasMaxLength(1000);
            entity.Property(e => e.P256dh).HasMaxLength(300);
            entity.Property(e => e.Auth).HasMaxLength(100);
            entity.Property(e => e.Email).HasMaxLength(200);
            entity.Property(e => e.Phone).HasMaxLength(30);
            entity.Property(e => e.Lang).IsRequired().HasMaxLength(5);
            entity.HasOne(e => e.TrackingLink).WithMany().HasForeignKey(e => e.TrackingLinkId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.TrackingLinkId, e.Endpoint }).IsUnique().HasFilter("\"Endpoint\" IS NOT NULL");
            entity.HasIndex(e => new { e.TrackingLinkId, e.Email }).IsUnique().HasFilter("\"Email\" IS NOT NULL");
        });

        modelBuilder.Entity<NotificationDelivery>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.EventKind).IsRequired().HasMaxLength(20);
            entity.Property(e => e.Error).HasMaxLength(1000);
            entity.HasOne(e => e.Subscription).WithMany().HasForeignKey(e => e.SubscriptionId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.RouteStop).WithMany().HasForeignKey(e => e.RouteStopId).OnDelete(DeleteBehavior.Cascade);
            // NULLS NOT DISTINCT: sin esto, dos avisos sin parada no chocarían y la guarda no serviría.
            entity.HasIndex(e => new { e.SubscriptionId, e.EventKind, e.RouteStopId }).IsUnique().AreNullsDistinct(false);
            // La cola del worker: solo lo que falta por salir, así el índice se queda chico aunque el historial crezca.
            entity.HasIndex(e => e.CreatedAt).HasFilter("\"SentAt\" IS NULL");
        });

        // InvoiceItem
        modelBuilder.Entity<InvoiceItem>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Total).HasPrecision(18, 2);
            entity.HasOne(e => e.Invoice)
                  .WithMany(i => i.Items)
                  .HasForeignKey(e => e.InvoiceId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // Lead
        modelBuilder.Entity<Lead>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired();
            entity.Property(e => e.Email).IsRequired();
        });

        // UserAffiliateMap
        modelBuilder.Entity<UserAffiliateMap>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.SupabaseUserId).IsRequired().HasMaxLength(64);
            entity.Property(e => e.Email).IsRequired().HasMaxLength(256);
            entity.Property(e => e.Profile).HasMaxLength(24);
            entity.HasIndex(e => e.SupabaseUserId);
            // Único por persona y negocio, pero solo para cuentas ya enganchadas: las invitaciones pendientes llevan
            // SupabaseUserId vacío y varias pueden convivir en el mismo negocio (antes solo cabía UNA).
            entity.HasIndex(e => new { e.SupabaseUserId, e.AffiliateId }).IsUnique().HasFilter("\"SupabaseUserId\" <> ''");
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            // Vínculo opcional Personal ↔ Equipo — SetNull para que borrar un TeamMember de
            // Personal no arrastre el acceso al dashboard, solo lo desvincule.
            entity.HasOne(e => e.TeamMember)
                  .WithMany()
                  .HasForeignKey(e => e.TeamMemberId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        // PlatformAdmin
        modelBuilder.Entity<PlatformAdmin>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.SupabaseUserId).IsRequired().HasMaxLength(64);
            entity.Property(e => e.Email).IsRequired().HasMaxLength(256);
            entity.HasIndex(e => e.SupabaseUserId);
            entity.HasIndex(e => e.Email).IsUnique();
        });

        // AdminImpersonationLog
        modelBuilder.Entity<AdminImpersonationLog>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.AdminSupabaseUserId).IsRequired().HasMaxLength(64);
            entity.Property(e => e.AdminEmail).IsRequired().HasMaxLength(256);
            entity.HasIndex(e => e.AdminSupabaseUserId);
            entity.HasIndex(e => e.AffiliateId);
        });

        // ── Helpdesk de soporte (ver Support.cs). Todo enlazado por llave. ──
        modelBuilder.Entity<SupportTicket>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Number).ValueGeneratedOnAdd();
            entity.HasIndex(e => e.Number).IsUnique();
            entity.Property(e => e.RequestedByUserId).HasMaxLength(64);
            entity.Property(e => e.RequestedByEmail).HasMaxLength(256);
            entity.Property(e => e.Channel).IsRequired().HasMaxLength(20);
            entity.Property(e => e.Subject).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Description).IsRequired().HasMaxLength(4000);
            entity.Property(e => e.ContextModule).HasMaxLength(60);
            entity.Property(e => e.ContextPath).HasMaxLength(300);
            entity.Property(e => e.Status).IsRequired().HasMaxLength(20);
            entity.Property(e => e.Priority).IsRequired().HasMaxLength(10);
            entity.Property(e => e.Period).IsRequired().HasMaxLength(7);
            entity.Property(e => e.ProposedWeightBy).HasMaxLength(256);
            entity.HasOne(e => e.Affiliate).WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.RequestType).WithMany().HasForeignKey(e => e.RequestTypeId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.AssignedAdmin).WithMany().HasForeignKey(e => e.AssignedAdminId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => new { e.AffiliateId, e.Period });
            entity.HasIndex(e => new { e.Status, e.LastActivityAt });
            entity.HasIndex(e => e.AssignedAdminId);
        });

        modelBuilder.Entity<SupportTicketMessage>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.AuthorKind).IsRequired().HasMaxLength(10);
            entity.Property(e => e.AuthorUserId).HasMaxLength(64);
            entity.Property(e => e.AuthorEmail).HasMaxLength(256);
            entity.Property(e => e.Body).IsRequired().HasMaxLength(4000);
            entity.HasOne(e => e.Ticket).WithMany(t => t.Messages).HasForeignKey(e => e.TicketId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => new { e.TicketId, e.CreatedAt });
        });

        modelBuilder.Entity<SupportRequestType>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Key).IsRequired().HasMaxLength(40);
            entity.HasIndex(e => e.Key).IsUnique();
            entity.Property(e => e.NameEs).IsRequired().HasMaxLength(80);
            entity.Property(e => e.NameEn).IsRequired().HasMaxLength(80);
            entity.Property(e => e.DescEs).HasMaxLength(300);
            entity.Property(e => e.DescEn).HasMaxLength(300);
            entity.Property(e => e.ImpactLevel).IsRequired().HasMaxLength(10);
        });

        modelBuilder.Entity<SupportPlanQuota>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Key).IsRequired().HasMaxLength(20);
            entity.HasIndex(e => e.Key).IsUnique();
            entity.Property(e => e.UpdatedBy).HasMaxLength(256);
        });

        modelBuilder.Entity<PlatformAdminPushSubscription>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Endpoint).IsRequired().HasMaxLength(1000);
            entity.HasIndex(e => e.Endpoint).IsUnique();
            entity.Property(e => e.P256dh).IsRequired().HasMaxLength(300);
            entity.Property(e => e.Auth).IsRequired().HasMaxLength(100);
            entity.Property(e => e.Lang).IsRequired().HasMaxLength(5);
            entity.HasOne(e => e.PlatformAdmin).WithMany().HasForeignKey(e => e.PlatformAdminId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.PlatformAdminId);
        });

        // ── Historial de configuración (ver ChangeHistory/ChangeHistoryInterceptor.cs) ──
        modelBuilder.Entity<ChangeSet>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ActorUserId).HasMaxLength(64);
            entity.Property(e => e.ActorEmail).HasMaxLength(256);
            entity.Property(e => e.ActorKind).IsRequired().HasMaxLength(10);
            entity.Property(e => e.ImpactLevel).IsRequired().HasMaxLength(10);
            entity.Property(e => e.RevertedBy).HasMaxLength(256);
            entity.HasOne<Affiliate>().WithMany().HasForeignKey(e => e.AffiliateId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<SupportTicket>().WithMany().HasForeignKey(e => e.SupportTicketId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(e => new { e.AffiliateId, e.CreatedAt });
            entity.HasIndex(e => e.SupportTicketId);
        });

        modelBuilder.Entity<ChangeRecord>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.EntityType).IsRequired().HasMaxLength(80);
            entity.Property(e => e.EntityName).HasMaxLength(200);
            entity.Property(e => e.Operation).IsRequired().HasMaxLength(10);
            entity.HasOne(e => e.ChangeSet).WithMany(s => s.Records).HasForeignKey(e => e.ChangeSetId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.ChangeSetId);
            entity.HasIndex(e => new { e.EntityType, e.EntityId });
        });

        // AffiliateNote
        modelBuilder.Entity<AffiliateNote>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.AuthorEmail).IsRequired().HasMaxLength(256);
            entity.Property(e => e.Text).IsRequired();
            entity.HasIndex(e => e.AffiliateId);
        });

        // AffiliateMilestone
        modelBuilder.Entity<AffiliateMilestone>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Key).IsRequired().HasMaxLength(100);
            entity.HasIndex(e => new { e.AffiliateId, e.Key }).IsUnique();
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // Canal
        modelBuilder.Entity<Canal>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ValorCrudo).IsRequired();
            entity.Property(e => e.EnlaceGenerado).IsRequired();
            entity.HasIndex(e => e.AffiliateId);
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // EventoInteraccion
        modelBuilder.Entity<EventoInteraccion>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.AffiliateId, e.Tipo, e.CreatedAt });
            entity.HasOne(e => e.Affiliate)
                  .WithMany()
                  .HasForeignKey(e => e.AffiliateId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Canal)
                  .WithMany()
                  .HasForeignKey(e => e.CanalId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        // AgentExecution
        modelBuilder.Entity<AgentExecution>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.IssueTitle).IsRequired();
            entity.Property(e => e.Repo).IsRequired();
            entity.Property(e => e.AgentRole).IsRequired();
            entity.Property(e => e.ModelUsed).IsRequired();
            entity.Property(e => e.CostUsd).HasPrecision(18, 8);
            entity.HasIndex(e => e.IssueNumber);
            entity.HasIndex(e => e.Status);
            entity.HasIndex(e => e.CreatedAt);
        });

        // Llaves que faltaban: enlaces que ya eran Guid pero sin FK declarada. Todo lo que acepta nulo queda en SetNull
        // (borrar el registro de origen no borra la historia); lo que es del negocio o de la ruta cae con él.
        modelBuilder.Entity<DeliveryItem>().HasOne<InventoryItem>().WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<DeliveryRoute>().HasOne<RouteTemplate>().WithMany().HasForeignKey(x => x.TemplateId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<VehiclePosition>().HasOne<DeliveryRoute>().WithMany().HasForeignKey(x => x.RouteId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<VehiclePosition>().HasOne<Affiliate>().WithMany().HasForeignKey(x => x.AffiliateId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<Delivery>().HasOne<Invoice>().WithMany().HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<Delivery>().HasOne<Payment>().WithMany().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<Delivery>().HasOne<Affiliate>().WithMany().HasForeignKey(x => x.AffiliateId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<Delivery>().HasOne<UserAffiliateMap>().WithMany().HasForeignKey(x => x.RegisteredByMapId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<RouteStop>().HasOne<Affiliate>().WithMany().HasForeignKey(x => x.AffiliateId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<RouteStopLine>().HasOne<Affiliate>().WithMany().HasForeignKey(x => x.AffiliateId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<RouteTemplateStop>().HasOne<Affiliate>().WithMany().HasForeignKey(x => x.AffiliateId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<Expense>().HasOne<Expense>().WithMany().HasForeignKey(x => x.SourceExpenseId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<Order>().HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<Order>().HasOne<StoreCustomer>().WithMany().HasForeignKey(x => x.StoreCustomerId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<Order>().HasOne<PriceList>().WithMany().HasForeignKey(x => x.PriceListId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<Order>().HasOne<Proposal>().WithMany().HasForeignKey(x => x.ProposalId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<Order>().HasOne<ShippingMethod>().WithMany().HasForeignKey(x => x.ShippingMethodId).OnDelete(DeleteBehavior.SetNull);
        // Despacho manual: código de la lista fija. El nombre de un transportista propio vive en Shipment → Carrier.
        // NOT VALID: valida lo nuevo sin revisar filas viejas (staging tiene una copia del nombre de antes de este cambio).
        modelBuilder.Entity<Order>().ToTable(t => t.HasCheckConstraint("CK_Orders_ShippingCarrier",
            "\"ShippingCarrier\" IS NULL OR \"ShippingCarrier\" IN ('usps','ups','fedex','dhl','other')"));
        // Ruta habitual del cliente = ruta fija (plantilla), no la ruta de un día.
        modelBuilder.Entity<Customer>().HasOne<RouteTemplate>().WithMany().HasForeignKey(x => x.RouteId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<Customer>().HasOne<PriceList>().WithMany().HasForeignKey(x => x.PriceListId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<Invoice>().HasOne<Invoice>().WithMany().HasForeignKey(x => x.ReplacesInvoiceId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<Invoice>().HasOne<Invoice>().WithMany().HasForeignKey(x => x.ReplacedByInvoiceId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<ContainerMovement>().HasOne<Delivery>().WithMany().HasForeignKey(x => x.DeliveryId).OnDelete(DeleteBehavior.SetNull);
    }
}
