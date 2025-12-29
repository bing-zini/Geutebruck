import { IConfirmationDialogOptions } from '@geutebrueck/shared/appearance/confirmation-dialog';

export const Texts = {
  mediaChannelStates: {
    enabled: 'Enabled',
    disabled: 'Disabled',
  },
  labels: {
    cameraControl: 'Camera control',
    mediaChannelState: 'Mediachannel state',
    ptzControl: 'PTZ control',
    metaDataControl: 'Send metadata',
  },
  tooltips: {
    mediaChannelState: 'Device does not provide sensor.',
    ptz: {
      supported: 'Device supports PTZ',
      notSupported: 'Device either does not support PTZ or could not connect',
    },
  },
};

export const SyncDialogOptions: IConfirmationDialogOptions = {
  title: 'Sync Sensors',
  message: 'Do you want to sync all sensors?',
  confirmLabel: 'Confirm',
  declineLabel: 'Cancel',
};

export const MAX_SENSOR_COUNT = 8;
