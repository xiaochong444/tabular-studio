using TabularStudio.Core.Diff;
using TabularStudio.Core.Model;
using TabularStudio.Core.Samples;
using TabularStudio.Core.Serialization;
using TabularStudio.Core.TomBridge;
using TabularStudio.Core.Undo;
using Xunit;

namespace TabularStudio.Tests;

public sealed class CoreAndSerializationTests
{
    [Fact]
    public void BimSerialization_RoundTrip_PreservesFullModelAndOfficialTomCompatibility()
    {
        var original = SampleModelFactory.CreateContosoRetailModel();
        var bim = BimSerializer.Serialize(original);
        var loaded = BimSerializer.Deserialize(bim);

        Assert.Equal(original.DatabaseName, loaded.DatabaseName);
        Assert.Equal(original.CompatibilityLevel, loaded.CompatibilityLevel);
        Assert.Equal(original.Tables.Count, loaded.Tables.Count);
        Assert.Equal(original.AllMeasures.Count(), loaded.AllMeasures.Count());
        Assert.Equal(original.Relationships.Count, loaded.Relationships.Count);
        Assert.Equal(original.Roles.Count, loaded.Roles.Count);
        Assert.Equal(original.Perspectives.Count, loaded.Perspectives.Count);
        Assert.Equal(original.Functions.Count, loaded.Functions.Count);
        Assert.Contains(loaded.Tables, t => t.IsCalculationGroup && t.CalculationGroup!.CalculationItems.Count == 5);

        // Verify Microsoft's official TOM JsonSerializer accepts our generated .bim!
        var tmsl = OfficialTomBridge.GenerateCreateOrReplaceTmsl(loaded, "ContosoTestDb");
        Assert.Contains("\"createOrReplace\"", tmsl);
        Assert.Contains("ContosoTestDb", tmsl);
    }

    [Fact]
    public void TmdlSerialization_RoundTrip_PreservesTablesMeasuresFunctionsAndRelationships()
    {
        var original = SampleModelFactory.CreateContosoRetailModel();
        var tempDir = Path.Combine(Path.GetTempPath(), "TabularStudioTests_" + Guid.NewGuid().ToString("N"));
        try
        {
            TmdlSerializer.SaveToTmdlFolder(original, tempDir);
            Assert.True(File.Exists(Path.Combine(tempDir, "database.tmdl")));
            Assert.True(File.Exists(Path.Combine(tempDir, "model.tmdl")));
            Assert.True(File.Exists(Path.Combine(tempDir, "relationships.tmdl")));
            Assert.True(File.Exists(Path.Combine(tempDir, "tables", "Sales.tmdl")));
            Assert.True(File.Exists(Path.Combine(tempDir, "functions", "Contoso.Math.SafeGrowth.tmdl")));

            var reloaded = TmdlSerializer.LoadFromPath(tempDir);
            Assert.Equal(original.DatabaseName, reloaded.DatabaseName);
            Assert.Equal(original.Tables.Count, reloaded.Tables.Count);
            Assert.Equal(original.Relationships.Count, reloaded.Relationships.Count);
            Assert.Equal(original.Functions.Count, reloaded.Functions.Count);
            Assert.NotNull(reloaded.GetTable("Sales")?.Measures.FirstOrDefault(m => m.Name == "Margin %"));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void UndoManager_And_ModelDiff_TrackAtomicChangesAndReversal()
    {
        var model = SampleModelFactory.CreateContosoRetailModel();
        var undo = new UndoManager();
        var beforeSnap = UndoManager.CaptureSnapshot(model);
        var beforeCopy = UndoManager.RestoreSnapshot(beforeSnap);

        var sales = model.GetTable("Sales")!;
        sales.AddMeasure("Test KPI", "SUM(Sales[Quantity])", "Test", "#,0");
        sales.Measures.First(m => m.Name == "Gross Margin").Description = "Updated description";
        undo.RecordChange("Add Test KPI & Update Description", beforeSnap, model);

        var diff = ModelDiffEngine.Compare(beforeCopy, model);
        Assert.True(diff.HasChanges);
        Assert.Equal(1, diff.AddedCount);
        Assert.Contains(diff.Changes, c => c.Action == DiffAction.Added && c.ObjectPath.EndsWith("Test KPI"));
        Assert.Contains(diff.Changes, c => c.Action == DiffAction.Modified && c.PropertyName == "Description");

        Assert.True(undo.CanUndo);
        var undone = undo.Undo()!;
        Assert.Null(undone.GetTable("Sales")!.Measures.FirstOrDefault(m => m.Name == "Test KPI"));
        Assert.True(undo.CanRedo);

        var redone = undo.Redo()!;
        Assert.NotNull(redone.GetTable("Sales")!.Measures.FirstOrDefault(m => m.Name == "Test KPI"));
    }
}
