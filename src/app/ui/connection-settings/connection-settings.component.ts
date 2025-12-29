import { CommonModule } from '@angular/common';
import {
  ChangeDetectionStrategy,
  ChangeDetectorRef,
  Component,
  computed,
  effect,
  inject,
  OnDestroy,
  Signal,
  signal,
} from '@angular/core';
import { ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatMenuModule } from '@angular/material/menu';
import { MatTooltipModule } from '@angular/material/tooltip';

import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ProgressBarMode } from '@angular/material/progress-bar';
import { ValuePair } from '@geutebrueck/shared/appearance';
import {
  CombinedString,
  ConnectionStates,
  ConnectionString,
  DEFAULT_PROTOCOL_PORTS,
  getPortByProtocol,
  PluginUiAreaComponent,
  PluginUiCombinedStringComponent,
  PluginUiNameComponent,
  PluginUiPasswordComponent,
  PluginUiPortComponent,
  ProtocolType,
  ProtocolTypes,
} from '@geutebrueck/shared/remote-plugins';
import { CountdownBuilder } from '@geutebrueck/shared/utils-helper';
import { debounceTime, Subject } from 'rxjs';
import { ConfigFacade } from '../../config.facade.service';
import { GetStatusText, Texts, URL_PATTERN, urlValid } from './values';

@Component({
  selector: 'gb-connection-settings',
  standalone: true,
  imports: [
    CommonModule,
    PluginUiAreaComponent,
    PluginUiCombinedStringComponent,
    PluginUiNameComponent,
    PluginUiPortComponent,
    PluginUiPasswordComponent,
    ReactiveFormsModule,
    MatInputModule,
    MatFormFieldModule,
    MatIconModule,
    MatButtonModule,
    MatMenuModule,
    MatTooltipModule,
  ],
  templateUrl: './connection-settings.component.html',
  styleUrls: ['./connection-settings.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ConnectionSettingsComponent implements OnDestroy {
  private readonly _configFacade = inject(ConfigFacade);
  private readonly _cdr = inject(ChangeDetectorRef);
  private readonly _countdownBuilder = inject(CountdownBuilder);
  private readonly COUNTDOWN_DURATION = 5;
  private readonly COUNTDOWN_INTERVAL = 0.5;
  private readonly countdown = this._countdownBuilder
    .build()
    .setDuration(this.COUNTDOWN_DURATION)
    .setInterval(this.COUNTDOWN_INTERVAL);

  private readonly countdownTrigger = new Subject<void>();
  readonly ConnectionStates = ConnectionStates;
  readonly texts = Texts;
  readonly label = signal(this.texts.labels.component);
  readonly settings = this._configFacade.connectionSettings;
  readonly feedback = this._configFacade.connectionFeedback;
  readonly requestingfeedback = this._configFacade.requestingFeedback;
  readonly connectionState = computed(() => this.feedback()?.status);
  readonly connectionStateView = computed(
    () => this.feedback()?.connectionState
  );
  readonly connectionStateTooltip = computed(() =>
    GetStatusText(this.connectionState() ?? 'Unknown')
  );
  readonly connectionStateTooltipDisabled = computed(
    () => this.feedback()?.connectionState === ConnectionStates.UNKNOWN
  );
  readonly connectionString = computed(() => this.settings().connectionString);

  readonly protocols = signal<ValuePair>({
    first: ProtocolTypes.HTTPS,
    second: ProtocolTypes.HTTP,
  });
  readonly combinedString = computed(() => ({
    prefix: this.connectionString().protocol,
    text: this.connectionString().host,
  }));
  readonly port = computed(() => this.connectionString().port);
  readonly username = computed(() => this.settings().username);
  readonly password = computed(() => this.settings().password);
  readonly passwordDisabed = computed(() => this.password() === '***');
  readonly progressBarMode: Signal<ProgressBarMode> = computed(() =>
    this.countdown.value()
      ? 'determinate'
      : this.requestingfeedback()
      ? 'buffer'
      : 'determinate'
  );
  readonly progressbarActive = computed(
    () => !!this.countdown.value() || this.requestingfeedback()
  );
  readonly progressBarProgress = computed(() => {
    const value = this.countdown.value();
    return value ? (value / this.COUNTDOWN_DURATION) * 100 : 0;
  });

  readonly deviceInterfaceTooltipDisabled = computed(
    () => this.connectionStateView() === ConnectionStates.SUCCESS
  );
  readonly deviceInterfaceDisabled = computed(
    () => this.connectionStateView() !== ConnectionStates.SUCCESS
  );
  readonly deviceInterfaceTooltip = signal(this.texts.tooltips.deviceInterface);

  constructor() {
    this.initializeDefaultValues();
    effect(() => {
      this.requestingfeedback();
      this._cdr.detectChanges();
    });
    this.subscribeFeedbackCountdown();
    this.subscribeCountdownTrigger();
    this.activateFeedbackTrigger();
  }

  ngOnDestroy() {
    if (this.debounceTimer) {
      clearTimeout(this.debounceTimer);
    }
  }

  private initializeDefaultValues() {
    const currentSettings = this.settings();
    
    // 기본값 설정
    this._configFacade.updateConnectionSettings({
      connectionString: {
        ...currentSettings.connectionString,
        protocol: ProtocolTypes.HTTPS,
        port: 8443
      }
    });
  }
  private subscribeFeedbackCountdown() {
    this.countdown.completed.pipe(takeUntilDestroyed()).subscribe(() => {
      const id = this._configFacade.id();
      if (!id) return;
      this._configFacade.fetchFeedback();
    });
  }
  private subscribeCountdownTrigger() {
    this.countdownTrigger
      .pipe(takeUntilDestroyed(), debounceTime(3000))
      .subscribe(() => this.countdown.start());
  }
  private activateFeedbackTrigger() {
    this.countdown.stop();

    if (
      this._configFacade.id() &&
      urlValid(this.connectionString()) &&
      this.username()
    )
      this.countdownTrigger.next();
  }
  portChanged(port: number) {
    this._configFacade.updateConnectionSettings({
      connectionString: { ...this.connectionString(), port },
    });
    this.activateFeedbackTrigger();
    this.debouncedRequestDeviceInfo();
  }
  usernameChanged(username: string) {
    this._configFacade.updateConnectionSettings({ username });
    this.activateFeedbackTrigger();
    this.debouncedRequestDeviceInfo();
  }
  passwordChanged(password: string | null) {
    this._configFacade.updateConnectionSettings({ password: password ?? '' });
    this.activateFeedbackTrigger();
    this.debouncedRequestDeviceInfo();
  }
  protocolAndHostChanged(update: CombinedString) {
    const protocol = update.prefix;
    const host = this.connectionString().host;
    const port = this.connectionString().port;
    const current = { protocol, host, port } as ConnectionString;

    let newProtocol: ProtocolType | undefined;
    let newHost: string | undefined;
    let newPort: number | undefined;

    newPort =
      current.port === DEFAULT_PROTOCOL_PORTS.HTTP ||
      current.port === DEFAULT_PROTOCOL_PORTS.HTTPS
        ? getPortByProtocol(update.prefix.toLowerCase() as ProtocolType)
        : undefined;

    const url = update.text;
    const match = url.match(URL_PATTERN);

    if (match) {
      newProtocol =
        match[1] === ProtocolTypes.HTTP || match[1] === ProtocolTypes.HTTPS
          ? (match[1] as ProtocolType)
          : undefined;
      newHost = match[2] ?? undefined;
      newPort = +match[3] || undefined;
    }

    this._configFacade.updateConnectionSettings({
      connectionString: { host: '', port, protocol },
    });
    this._cdr.detectChanges();

    this._configFacade.updateConnectionSettings({
      connectionString: {
        protocol: newProtocol ?? protocol,
        host: newHost ?? update.text ?? host,
        port: newPort ?? current.port,
      },
    });
    this.activateFeedbackTrigger();
    this.debouncedRequestDeviceInfo();
  }
  openDeviceInterface(): void {
    const connectionString = this.connectionString();
    window.open(
      `${connectionString.protocol}://${connectionString.host}:${connectionString.port}`,
      '_blank'
    );
  }

  private debounceTimer: any = null;

  private debouncedRequestDeviceInfo() {
    // 이전 타이머가 있으면 취소
    if (this.debounceTimer) {
      clearTimeout(this.debounceTimer);
    }
    
    // 1초 후에 API 요청
    this.debounceTimer = setTimeout(() => {
      this.checkAndRequestDeviceInfo();
    }, 1000);
  }

  private checkAndRequestDeviceInfo() {
    const connectionString = this.connectionString();
    const username = this.username();
    const password = this.password();
    
    if (connectionString.host && username && password) {
      this.requestDeviceInfo();
    }
  }

  private requestDeviceInfo() {
    const connectionString = this.connectionString();
    const username = this.username();
    const password = this.password();
    
    if (!connectionString.host || !username || !password) {
      return;
    }

    const aiBridgeApiUrl = `${connectionString.protocol}://${connectionString.host}:${connectionString.port}`;
    const aiBridgeZmqUrl = `tcp://${connectionString.host}:8888`;

    this._configFacade.updateIndividualSettings({
      AIBridgeIpAddress: connectionString.host,
      AIBridgeApiUrl: aiBridgeApiUrl,
      AIBridgeZmqUrl: aiBridgeZmqUrl,
      AIBridgeZmqPort: 8888,
      AIBridgeUsername: username,
      AIBridgePassword: password
    });
  }

}
