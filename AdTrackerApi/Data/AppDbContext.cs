using Microsoft.EntityFrameworkCore;
using AdTrackerApi.Models;

namespace AdTrackerApi.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Campaign> Campaigns => Set<Campaign>();
    public DbSet<AdEvent> AdEvents => Set<AdEvent>();
}