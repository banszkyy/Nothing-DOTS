using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using UnityEngine;
using UnityEngine.UIElements;

public class FactoryManager : Singleton<FactoryManager>, IUISetup<Entity>, IUICleanup
{
    [SerializeField, NotNull] AllPrefabs? Prefabs = default;

    [Header("UI")]

    [SerializeField, NotNull] VisualTreeAsset? UI_UnitItem = default;
    [SerializeField, NotNull] VisualTreeAsset? Tooltip = default;


    FactorySchema? ui;

    Entity selectedFactoryEntity = Entity.Null;
    Factory selectedFactory;

    float refreshAt;
    float refreshedBySyncAt;
    float syncAt;

    void Update()
    {
        if (!ui.IsVisible()) return;

        if (Time.time >= refreshAt ||
            refreshedBySyncAt != UnitsSystemClient.LastSynced.Data)
        {
            refreshedBySyncAt = UnitsSystemClient.LastSynced.Data;
            if (!ConnectionManager.ClientOrDefaultWorld.EntityManager.Exists(selectedFactoryEntity))
            {
                UIManager.Instance.CloseUI(this);
                return;
            }

            RefreshUI(selectedFactoryEntity);
            refreshAt = Time.time + 1f;
        }

        if (Time.time >= syncAt)
        {
            syncAt = Time.time + 5f;
            UnitsSystemClient.Refresh(ConnectionManager.ClientOrDefaultWorld.Unmanaged);
        }

        selectedFactory = ConnectionManager.ClientOrDefaultWorld.EntityManager.GetComponentData<Factory>(selectedFactoryEntity);

        if (selectedFactory.Current.Name == default || !ConnectionManager.ClientOrDefaultWorld.Unmanaged.GetSystem<PlayerSystemClient>().TryGetLocalPlayer(out Player player)) return;

        float resourcesPortionUsed = math.min(selectedFactory.Current.RequiredResources - (selectedFactory.TakenResources + selectedFactory.TakenResourcesPortion), selectedFactory.ProductionSpeed * selectedFactory.Current.RateMultiplier * Time.deltaTime);
        resourcesPortionUsed = math.min(resourcesPortionUsed, player.Resources);
        selectedFactory.TakenResourcesPortion += resourcesPortionUsed;

        if (selectedFactory.TakenResourcesPortion is >= 1 or <= -1)
        {
            uint resourcesUsed = (uint)selectedFactory.TakenResourcesPortion;
            selectedFactory.TakenResourcesPortion -= resourcesUsed;
            selectedFactory.TakenResources += resourcesUsed;
        }

        if (selectedFactory.TakenResources >= selectedFactory.Current.RequiredResources)
        {
            refreshAt = math.min(refreshAt, Time.time + .1f);
            ui.CurrentProgressbar.value = 1f;
        }
        else
        {
            ui.CurrentProgressbar.value = (selectedFactory.TakenResources + selectedFactory.TakenResourcesPortion) / selectedFactory.Current.RequiredResources;
        }
    }

    public void Setup(VisualElement ui, Entity factoryEntity)
    {
        this.ui = new(ui);

        selectedFactoryEntity = factoryEntity;
        selectedFactory = ConnectionManager.ClientOrDefaultWorld.EntityManager.GetComponentData<Factory>(selectedFactoryEntity);
        RefreshUI(factoryEntity);

        syncAt = 0f;
    }

    public void RefreshUI(Entity factoryEntity)
    {
        if (!ui.IsVisible()) return;

        EntityManager entityManager = ConnectionManager.ClientOrDefaultWorld.EntityManager;

        ui.AvailableScrollview.Clear();
        ui.QueueScrollview.Clear();

        DynamicBuffer<BufferedProducingUnit> queue = entityManager.GetBuffer<BufferedProducingUnit>(factoryEntity);

        ui.QueueScrollview.SyncList<BufferedProducingUnit, UnitItemSchema>(queue, UI_UnitItem, (item, element, recycled) =>
        {
            UnitPrefab v = Prefabs.Units.First(v => v.Prefab.name == item.Name.ToString());
            element.Root.userData = item.Name.ToString();
            element.Thumbnail.image = v.Thumbnail;
            element.LabelResources.text = v.RequiredResources.ToString();
            element.Root.tooltip = item.Name.ToString();
            Tooltips.Instance.Reregister(element.Root, Tooltip, tooltipContent => UnitStatManager.Populate(v, tooltipContent, Prefabs.Units));
        });

        ui.AvailableScrollview.SyncList<BufferedUnit, UnitItemSchema>(UnitsSystemClient.GetInstance(entityManager.WorldUnmanaged).Units, UI_UnitItem, (item, element, recycled) =>
        {
            UnitPrefab v = Prefabs.Units.First(v => v.Prefab.name == item.Name.ToString());
            element.Root.userData = item.Name.ToString();
            element.Thumbnail.image = v.Thumbnail;
            element.LabelResources.text = item.RequiredResources.ToString();
            element.Root.tooltip = item.Name.ToString();
            if (!recycled) element.ButtonSelect.clicked += () => QueueUnit((string)element.Root.userData);
            Tooltips.Instance.Reregister(element.Root, Tooltip, tooltipContent => UnitStatManager.Populate(v, tooltipContent, Prefabs.Units));
        });

        if (selectedFactory.Current.Name != default)
        {
            ui.CurrentProgressbar.value = (selectedFactory.TakenResources + selectedFactory.TakenResourcesPortion) / selectedFactory.Current.RequiredResources;
            ui.CurrentContainer.style.visibility = Visibility.Visible;

            VisualElement? _element = ui.CurrentContainer.Children().FirstOrDefault();
            if (_element is null)
            {
                _element = UI_UnitItem.Instantiate();
                ui.CurrentContainer.Add(_element);
            }
            UnitItemSchema element = new(_element);

            UnitPrefab v = Prefabs.Units.First(v => v.Prefab.name == selectedFactory.Current.Name.ToString());
            element.Root.userData = selectedFactory.Current.Name.ToString();
            element.Thumbnail.image = v.Thumbnail;
            element.LabelResources.text = v.RequiredResources.ToString();
            element.Root.tooltip = selectedFactory.Current.Name.ToString();
            Tooltips.Instance.Reregister(element.Root, Tooltip, tooltipContent => UnitStatManager.Populate(v, tooltipContent, Prefabs.Units));
        }
        else
        {
            ui.CurrentProgressbar.value = 0f;
            ui.CurrentContainer.style.visibility = Visibility.Hidden;
        }
    }

    void QueueUnit(string unitName)
    {
        EntityManager entityManager = ConnectionManager.ClientOrDefaultWorld.EntityManager;

        using EntityQuery unitDatabaseQ = entityManager.CreateEntityQuery(typeof(UnitDatabase));
        if (!unitDatabaseQ.TryGetSingletonEntity<UnitDatabase>(out Entity unitDatabase))
        {
            Debug.LogError($"{DebugEx.ClientPrefix} Failed to get `{nameof(UnitDatabase)}` entity singleton");
            return;
        }

        DynamicBuffer<BufferedUnit> units = entityManager.GetBuffer<BufferedUnit>(unitDatabase, true);

        BufferedUnit unit = units.FirstOrDefault(static (v, c) => v.Name == c, unitName);

        if (unit.Prefab == Entity.Null)
        {
            Debug.LogError($"{DebugEx.ClientPrefix} Unit \"{unitName}\" not found in the database");
            return;
        }

        GhostInstance ghostInstance = entityManager.GetComponentData<GhostInstance>(selectedFactoryEntity);

        NetcodeUtils.CreateRPC(ConnectionManager.ClientOrDefaultWorld.Unmanaged, new FactoryQueueUnitRequestRpc()
        {
            Unit = unit.Name,
            Entity = ghostInstance,
            Source = default,
        });

        if (ConnectionManager.ClientOrDefaultWorld.IsClient())
        {
            if (selectedFactory.Current.Name == default)
            {
                selectedFactory.Current = new BufferedProducingUnit()
                {
                    Name = unit.Name,
                    Prefab = unit.Prefab,
                    RateMultiplier = unit.RateMultiplier,
                    RequiredResources = unit.RequiredResources,
                };
                selectedFactory.TakenResources = 0;
                selectedFactory.TakenResourcesPortion = 0f;
            }
            else
            {
                DynamicBuffer<BufferedProducingUnit> queue = entityManager.GetBuffer<BufferedProducingUnit>(selectedFactoryEntity);
                queue.Add(new BufferedProducingUnit()
                {
                    Name = unit.Name,
                    Prefab = unit.Prefab,
                    RateMultiplier = unit.RateMultiplier,
                    RequiredResources = unit.RequiredResources,
                });
            }
        }
        refreshAt = Time.time + .1f;
    }

    public void Cleanup()
    {
        selectedFactoryEntity = Entity.Null;
        selectedFactory = default;
        refreshAt = float.PositiveInfinity;
        ui = null;
    }
}
