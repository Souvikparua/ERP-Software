import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute } from '@angular/router';
import { map } from 'rxjs/operators';
import { MatIconModule } from '@angular/material/icon';

/**
 * The landing page for every module that is on the roadmap but not built yet.
 *
 * It exists so that a sidebar showing the full product never produces a 404 or a dead link. The
 * feature name and its group come from the route's `data`, which the router fills in from the nav
 * model - so this one component serves ~80 not-yet-built screens, and each becomes real by pointing
 * its route at a real component instead.
 */
@Component({
  selector: 'app-coming-soon',
  standalone: true,
  imports: [MatIconModule],
  templateUrl: './coming-soon.html',
  styleUrl: './coming-soon.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ComingSoonComponent {
  private readonly route = inject(ActivatedRoute);

  private readonly data = toSignal(
    this.route.data.pipe(map((d) => ({ title: (d['title'] as string) ?? 'This module', group: (d['group'] as string) ?? '' }))),
    { initialValue: { title: 'This module', group: '' } },
  );

  readonly title = () => this.data().title;
  readonly group = () => this.data().group;
}
