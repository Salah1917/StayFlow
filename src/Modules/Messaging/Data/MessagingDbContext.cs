using Microsoft.EntityFrameworkCore;
using StayFlow.Modules.Messaging.Domain;

namespace StayFlow.Modules.Messaging.Data;

public sealed class MessagingDbContext : DbContext
{
    public const string SchemaName = "messaging";

    public MessagingDbContext(DbContextOptions<MessagingDbContext> options) : base(options)
    {
    }

    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<ChatMessage> Messages => Set<ChatMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(SchemaName);

        modelBuilder.Entity<Conversation>(entity =>
        {
            entity.ToTable("conversations");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(x => x.ListingId).HasColumnName("listing_id").IsRequired();
            entity.Property(x => x.GuestId).HasColumnName("guest_id").IsRequired();
            entity.Property(x => x.HostId).HasColumnName("host_id").IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
            entity.Property(x => x.LastMessageAt).HasColumnName("last_message_at");
            entity.Property(x => x.LastMessagePreview).HasColumnName("last_message_preview").HasMaxLength(200);
            entity.Property(x => x.FirstGuestMessageAt).HasColumnName("first_guest_message_at");
            entity.Property(x => x.FirstHostReplyAt).HasColumnName("first_host_reply_at");
            entity.Property(x => x.ResponseTimeMinutes).HasColumnName("response_time_minutes");

            entity.HasIndex(x => new { x.GuestId, x.HostId, x.ListingId })
                .IsUnique()
                .HasDatabaseName("ux_conversations_guest_host_listing");
            entity.HasIndex(x => x.HostId).HasDatabaseName("ix_conversations_host_id");
        });

        modelBuilder.Entity<ChatMessage>(entity =>
        {
            entity.ToTable("messages");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(x => x.ConversationId).HasColumnName("conversation_id").IsRequired();
            entity.Property(x => x.SenderId).HasColumnName("sender_id").IsRequired();
            entity.Property(x => x.ClientMessageId).HasColumnName("client_message_id").HasMaxLength(128);
            entity.Property(x => x.Body).HasColumnName("body").HasMaxLength(ChatMessage.MaxBodyLength).IsRequired();
            entity.Property(x => x.WasMasked).HasColumnName("was_masked").IsRequired();
            entity.Property(x => x.ReadAt).HasColumnName("read_at");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();

            entity.HasIndex(x => new { x.ConversationId, x.CreatedAt, x.Id })
                .HasDatabaseName("ix_messages_conversation_created_id");
            entity.HasIndex(x => new { x.ConversationId, x.ClientMessageId })
                .IsUnique()
                .HasFilter("[client_message_id] IS NOT NULL")
                .HasDatabaseName("ux_messages_conversation_client_msg");
        });

        base.OnModelCreating(modelBuilder);
    }
}
