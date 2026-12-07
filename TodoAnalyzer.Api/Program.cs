

using TodoAnalyzer.Core;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

// Swagger servisleri
builder.Services.AddSwaggerGen();

// Core servisleri (GitHub, tarama, manifest, toplama) ve ayarları.
builder.Services.AddTodoAnalyzerCore(
    builder.Configuration,
    builder.Environment.ContentRootPath);

// Sunum (demo) servisi: yalnızca Api'de kullanılır, tez verisine yazmaz.
builder.Services.AddScoped<TodoAnalyzer.Core.Services.DemoAnalysisService>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwagger(); 
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();
