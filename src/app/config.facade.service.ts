import { computed, inject, Injectable, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import {
  ConnectionSettings,
  CreateMediaChannel,
  CreateSensor,
  DEFAULT_CONNECTION_SETTINGS,
  DEFAULT_ESSENTIALS,
  DeviceFeedback,
  EssentialSettings,
  MediaChannel,
  PluginSettings,
  RemotePluginsSharedService,
  Sensor,
} from '@geutebrueck/shared/remote-plugins';
import { isEqual } from 'lodash';
import { debounceTime, Subject, tap } from 'rxjs';
import {
  getNewSensorName,
  getNextOpenIds,
} from './ui/sensors-group/sensor/values';
import { MAX_SENSOR_COUNT } from './ui/sensors-group/values';

@Injectable()
export class ConfigFacade {
  private readonly _api = inject(RemotePluginsSharedService);
  returnChannelOpen = true;

  private readonly _id = signal<string | undefined>(undefined);
  private readonly _lastSettings = signal<PluginSettings | undefined>(
    undefined
  );
  private readonly _mediaChannels = signal<MediaChannel[]>([]);
  private readonly _connectionSettings = signal<ConnectionSettings>({
    ...DEFAULT_CONNECTION_SETTINGS,
  });
  private readonly _essentialSettings = signal<EssentialSettings>({
    ...DEFAULT_ESSENTIALS,
  });
  private readonly _sensors = signal<Sensor[]>([]);
  private readonly _individualSettings = signal<unknown | undefined>(undefined);

  private readonly _feedback = signal<DeviceFeedback | undefined>(undefined);
  private readonly _requestingFeedback = signal(false);
  private readonly _updatingSettings = signal(false);
  private readonly _creatingSensors = signal(false);
  private readonly _deletingSensor = signal(false);
  private readonly _creatingMediaChannel = signal(false);
  private readonly _settings = computed(() => {
    const connectionSettings = this._connectionSettings();
    const essentialSettings = this._essentialSettings();
    const sensors = this._sensors();
    const individualSettings = this._individualSettings();
    const id = this.id();

    return {
      connectionSettings,
      essentialSettings,
      streamingSettings: sensors,
      individualSettings,
      id,
    } as PluginSettings;
  });
  private readonly updatedSettings = computed(() => {
    const current = this._settings();
    const last = this._lastSettings();

    return isEqual(last, current) || !current.id ? undefined : current;
  });
  private readonly _refreshSensorGroup = new Subject<void>();
  readonly refreshSensorGroup$ = this._refreshSensorGroup.asObservable();
  readonly syncDisabled = computed(
    () => this._sensors().length <= 1 || this.creatingSensors()
  );
  readonly settings = toSignal(
    toObservable(this.updatedSettings).pipe(
      tap(() => {
        this.returnChannelOpen = false;
      }),
      debounceTime(750)
    ),
    { initialValue: undefined }
  );
  readonly id = this._id.asReadonly();
  readonly connectionSettings = this._connectionSettings.asReadonly();
  readonly connectionFeedback = computed(
    () => this._feedback()?.connectionFeedback
  );
  readonly sensorsFeedback = computed(
    () => this._feedback()?.streamingBehaviourFeedback
  );
  readonly requestingFeedback = this._requestingFeedback.asReadonly();
  readonly updatingSettings = this._updatingSettings.asReadonly();
  readonly creatingSensors = this._creatingSensors.asReadonly();
  readonly deletingSensor = this._deletingSensor.asReadonly();
  readonly creatingMediaChannel = this._creatingMediaChannel.asReadonly();
  readonly essentialSettings = this._essentialSettings.asReadonly();
  readonly sensors = this._sensors.asReadonly();
  readonly individualSettings = this._individualSettings.asReadonly();
  readonly mediaChannels = this._mediaChannels.asReadonly();
  readonly unusedMediaChannels = computed(() =>
    this._mediaChannels().filter(
      ({ source }) =>
        !source || source === '00000000-0000-0000-0000-000000000000'
    )
  );
  readonly sensorIndex = signal(0);
  private updateSensorAndChannelNames(previous: string, next: string) {
    this._sensors.update((sensors) =>
      sensors.map((sensor) => {
        if (
          sensor.mediaChannel?.name &&
          sensor.mediaChannel?.name === sensor.name
        )
          sensor.mediaChannel.name = replaceBaseIfDerived(
            previous,
            sensor.mediaChannel.name,
            next
          );
        sensor.name = replaceBaseIfDerived(previous, sensor.name, next);

        return sensor;
      })
    );
  }
  refreshSensorGroup() {
    this._refreshSensorGroup.next();
  }
  updateSettings(settings: PluginSettings | any) {
    this.updateId(settings.id);
    
    // AI Bridge 플러그인의 경우 channelSettings 구조 사용
    if (settings.deviceSettings && settings.channelSettings) {
      this.updateConnectionSettings({ ...settings.deviceSettings.connectionSettings });
      this.updateEssentialSettings({ ...settings.deviceSettings.essentials });
      
      const streamingSettings = settings.channelSettings.map((channel: any) => ({
        id: channel.headId,
        name: channel.name || `Sensor ${channel.headId + 1}`,
        imageModuleID: channel.imageModuleId,
        ptzControl: channel.ptzControl,
        sendMetaData: channel.sendMetaData,
        mediaChannel: undefined,
        streamingBehaviourSettings: channel.streamingSettings
      }));
      this.updateSensors(streamingSettings);
      
      const individualSettings = { ...settings.deviceSettings.individualSettings };
      if (!individualSettings.AIBridgeZmqUrl) {
        individualSettings.AIBridgeZmqUrl = 'tcp://localhost:8888';
      }
      this.updateIndividualSettings(individualSettings);
    } else {
      // 기존 PluginSettings 구조 사용
      this.updateConnectionSettings({ ...settings.connectionSettings });
      this.updateEssentialSettings({ ...settings.essentialSettings });
      this.updateSensors([...settings.streamingSettings]);
      this.updateIndividualSettings({ ...settings.individualSettings });
    }

    this._lastSettings.set(settings);
  }
  updateId(id: string) {
    this._id.set(id);
  }
  updateConnectionSettings(update: Partial<ConnectionSettings>): void {
    this._connectionSettings.update((current) => {
      return { ...current, ...update };
    });
  }
  updateEssentialSettings(update: Partial<EssentialSettings>): void {
    this._essentialSettings.update((current) => {
      if (update.deviceName)
        this.updateSensorAndChannelNames(current.deviceName, update.deviceName);
      return { ...current, ...update };
    });
  }
  updateSensors(update: Sensor[]): void {
    this._sensors.set([...update]);
  }
  updateSensor(id: number, update: Partial<Sensor>): void {
    const index = this._sensors().findIndex((sensor) => sensor.id === id);
    if (index === -1) return;
    this._sensors.update((current) => {
      const channel = current[index].mediaChannel;
      if (update.name && channel?.name === current[index].name)
        channel.name = update.name;

      current[index] = { ...current[index], ...update };
      return current;
    });
  }
  updateMediaChannels(mediaChannels: MediaChannel[]) {
    this._mediaChannels.set(
      [...mediaChannels].sort((a, b) => (a.name < b.name ? -1 : 1))
    );
  }
  updateMediaChannel(mediaChannel: MediaChannel) {
    this._api.deviceActionDispatcher.UpdateMediaChannel(mediaChannel);
  }
  updateMediaChannelsLocal(updatesChannels: MediaChannel[]) {
    this._mediaChannels.update((current) =>
      current.map(
        (current) =>
          updatesChannels.find((updated) => updated.id === current.id) ??
          current
      )
    );
  }

  updateFeedback(update: DeviceFeedback): void {    
    this._feedback.update((current) =>
      current ? { ...current, ...update } : { ...update }
    );
    const possibleSensorCount =
      update.streamingBehaviourFeedback?.cameraHeads.length;

    if (possibleSensorCount) {
      const currentSensorsCount = this._sensors().length;
      const misssingSensorsCount = possibleSensorCount - currentSensorsCount;
      if (misssingSensorsCount) {
        this.createSensors(misssingSensorsCount);
      }
    }
    this.isRequestingFeedback(false);
  }
  updateIndividualSettings(update: Partial<unknown>) {
    this._individualSettings.update((current) =>
      current ? { ...current, ...update } : { ...update }
    );
  }
  fetchFeedback(): void {
    const id = this._id();
    if (!id) return;
    
    this.updateFeedback({});
    this.isRequestingFeedback(true);
    this._api.deviceActionDispatcher.GetDeviceFeedBack(id);
  }
  fetchMediaChannels(all = false) {
    if (all) this._api.deviceActionDispatcher.GetMediaChannels();
    else {
      const id = this._id();
      if (!id) return;
      this._api.deviceActionDispatcher.GetMediaChannels(id);
    }
  }
  createSensor(name: string, id: number): void {
    const deviceId = this._id();
    if (!deviceId) return;
    this._api.deviceActionDispatcher.CreateSensor({ deviceId, name, id });
    this.isCreatingSensors(true);
  }
  createSensors(count: number) {
    const deviceId = this._id();
    if (!deviceId) return;

    const sensors: CreateSensor[] = [];

    const openIds = getNextOpenIds(this._sensors(), MAX_SENSOR_COUNT);
    if (!openIds.length) return;

    for (let index = 0; index < count; index++) {
      const id = openIds[index];
      const deviceName = this._essentialSettings().deviceName;
      const name = getNewSensorName(deviceName, id);

      sensors.push({
        deviceId,
        id,
        name,
      });
    }
    if (sensors.length === count) {
      this._api.deviceActionDispatcher.CreateSensors(sensors);
      this.isCreatingSensors(true);
    }
  }
  addCreatedSensors(sensors: Sensor[]) {
    this._sensors.update((current) => [...current, ...sensors]);
    this.isCreatingSensors(false);
  }
  addCreatedSensor(sensor: Sensor) {
    this.addCreatedSensors([sensor]);
    this.sensorIndex.set(sensor.id);
  }
  deleteSensor(sensor: Sensor): void {
    this._api.deviceActionDispatcher.DeleteSensor(sensor);
    this.isDeletingSensor(true);
  }
  removeDeletedSensor(sensorId: number) {
    this._sensors.update((current) => [
      ...current.filter((sensor) => sensor.id !== sensorId),
    ]);
    this.isDeletingSensor(false);
  }
  createMediaChannel(mediaChannel: CreateMediaChannel) {
    this._api.deviceActionDispatcher.CreateMediaChannel(mediaChannel);
    this.isCreatingMediaChannel(true);
  }
  addCreatedMediaChannel(mediaChannel: MediaChannel) {
    const sensorId = this._sensors().find(
      (sensor) => sensor.imageModuleID === mediaChannel.source
    )?.id;
    if (sensorId === undefined) return;
    this.updateSensor(sensorId, { mediaChannel });
  }

  syncSensorSettings(value: Sensor) {
    this._sensors.update((sensors) =>
      sensors.map((current) => ({
        ...value,
        id: current.id,
        name: current.name,
        imageModuleID: current.imageModuleID,
        mediaChannel: current.mediaChannel,
      }))
    );
    this.refreshSensorGroup();
  }

  isRequestingFeedback(isRequesting: boolean) {
    this._requestingFeedback.set(isRequesting);
  }
  isUpdatingSettings(isUpdating: boolean) {
    this._updatingSettings.set(isUpdating);
  }
  isCreatingSensors(isCreating: boolean) {
    this._creatingSensors.set(isCreating);
  }
  isDeletingSensor(isDeleting: boolean) {
    this._deletingSensor.set(isDeleting);
  }
  isCreatingMediaChannel(isCreating: boolean) {
    this._creatingMediaChannel.set(isCreating);
  }
}

function replaceBaseIfDerived(
  base: string,
  derived: string,
  newValue: string
): string {
  const pattern = new RegExp(`^${base} (00[1-9]|0[1-9][0-9]|[1-9][0-9]{2})$`);
  if (pattern.test(derived)) derived = derived.replace(base, newValue);

  return derived;
}
