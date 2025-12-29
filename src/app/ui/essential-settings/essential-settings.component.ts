import { CommonModule } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
} from '@angular/core';
import {
  PluginUiAreaComponent,
  PluginUiNameComponent,
} from '@geutebrueck/shared/remote-plugins';
import { ConfigFacade } from '../../config.facade.service';
import { TEXTS } from './values';

@Component({
  selector: 'gb-essential-settings',
  standalone: true,
  imports: [CommonModule, PluginUiAreaComponent, PluginUiNameComponent],
  templateUrl: './essential-settings.component.html',
  styleUrls: ['./essential-settings.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class EssentialSettingsComponent {
  private readonly _configFacade = inject(ConfigFacade);

  readonly texts = TEXTS;
  readonly essentials = this._configFacade.essentialSettings;
  readonly name = computed(() => this.essentials().deviceName);
  readonly server = computed(() => this.essentials().server ?? '');

  nameChanged(deviceName: string) {
    this._configFacade.updateEssentialSettings({ deviceName });
  }

  serverChanged(server: string) {
    this._configFacade.updateEssentialSettings({ server });
  }
}
