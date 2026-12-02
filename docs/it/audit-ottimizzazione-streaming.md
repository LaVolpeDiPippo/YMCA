# Audit aggiuntivo: shader, texture, asset e pressione di memoria

## Ambito

Questo branch parte da `fix` e aggiunge due modifiche conservative nei percorsi texture e shader mesh. Non è stato possibile compilare il progetto né misurare il gioco su Windows/D3D12 da questo ambiente: i benefici descritti sono effetti attesi dal codice, non benchmark dichiarati.

## Modifiche

### 1. Lettura texture durante il remapping della memoria

Il launcher usa `VICTORY_TEXTURE_NO_WAIT=1`. Prima, se il runtime stava rimappando la memoria del titolo, il refresh texture rinunciava subito alla lettura diretta e passava al percorso di lettura kernel/fill. In una rimappatura molto breve questo può produrre una lettura parziale o rimandare la texture, anche quando il mapping sarebbe tornato disponibile quasi immediatamente.

Ora il refresh concede una finestra limitata tramite `VICTORY_TEXTURE_LOCK_WAIT_US`:
- default: 250 microsecondi;
- massimo: 2.000 microsecondi;
- valore 0: comportamento immediato precedente;
- dopo i primi tentativi brevi il thread cede lo slot CPU invece di continuare a fare busy-wait.

La lock è comunque detenuta per tutta la lettura diretta, quindi impedisce al runtime di cambiare mapping durante il prelievo. Se il remapping dura più della finestra, il codice usa esattamente il precedente percorso alternativo; non attende senza limite e non cambia formati, mip, risoluzione o qualità delle texture.

### 2. Cache delle traduzioni mesh collegate

La cache `LINKED` di `pipeline.rs` conservava forti riferimenti `Arc` alle versioni tradotte dei mesh shader e dei pixel shader associati. Anche dopo il rilascio delle pipeline, quelle voci potevano trattenere i container e il DXIL tradotto per tutta la sessione.

La cache ora è un LRU in memoria con un limite espresso in byte:
- conserva le coppie mesh/pixel usate di recente per evitare di ricollegarle ad ogni ricreazione della pipeline;
- il budget predefinito è 64 MiB ed è configurabile con `VICTORY_LINKED_SHADER_CACHE_MB` (0 disabilita la conservazione; massimo 1.024 MiB). La stima considera le capacità allocate dei container, del DXIL e delle principali liste di metadati;
- quando il budget è superato vengono espulse prima le coppie meno recenti; gli oggetti ancora usati da una pipeline restano vivi grazie ai loro riferimenti;
- anche il numero di chiavi, incluse quelle con errori memorizzati, è limitato a 8.192.

La cache persistente su disco delle traduzioni shader e la pipeline library D3D12 restano attive: non si rinuncia ai risultati compilati tra un avvio e l'altro. Le coppie collegate più recenti vengono inoltre riutilizzate in memoria; quelle espulse per fare spazio possono richiedere un nuovo collegamento se il titolo le richiede ancora.

## Cose lasciate intenzionalmente invariate

- **Memoria swap/pagefile:** non vengono bloccate pagine in RAM con `VirtualLock` né precaricata indiscriminatamente la memoria virtuale. Il file sparse di XMem riduce la pressione sul commit, ma non rende residenti gratuitamente i dati toccati. Forzare il prefetch può aumentare il working set e peggiorare proprio il paging su sistemi con poca RAM libera.
- **DirectStorage:** resta il budget di staging condiviso; aumentarlo senza misurare i picchi di RAM potrebbe moltiplicare i buffer sorgente, intermedi di decompressione e bounce buffer.
- **Texture store su disco:** resta disabilitato per default. Il suo riuso si basa sulla somiglianza dei mip più piccoli; due texture diverse potrebbero condividere quel prefisso ma avere mip grandi differenti. Abilitarlo globalmente rischierebbe di mostrare texture sbagliate.
- **Residenza VRAM e snapshot GPU:** non sono stati ridotti né modificati: pagine mancanti o snapshot rimossi troppo presto possono causare asset mancanti, illuminazione errata o geometria corrotta.
- **Qualità grafica:** nessuna riduzione di risoluzione, mip, formato, dettaglio, shader o budget di geometria.

## Compilazione e caricamento

Il repository ha già due livelli persistenti distinti: cache delle traduzioni shader e D3D12 pipeline library. Per popolare anche le pipeline note non ancora incontrate in una sessione, usare la funzione offline di warm-up shader del launcher quando il gioco è chiuso; non eseguirla insieme al gioco, perché competerebbe per CPU, memoria e I/O. Questo branch non forza una compilazione completa ad ogni avvio. Il nuovo LRU evita di ricollegare continuamente le coppie mesh/pixel più utilizzate senza mantenere una cache illimitata.

La memoria virtuale file-backed viene portata in RAM dal memory manager di Windows quando è effettivamente letta. Senza misure di page fault, hard faults, working set, commit, latenza disco e coda I/O non è corretto dichiarare più veloce il trasferimento swap→RAM né aumentare aggressivamente il prefetch.

## Verifiche ancora necessarie

1. Compilazione Windows con il toolchain e le dipendenze bloccate del repository.
2. Esecuzione dei test unitari, inclusi i due test Windows per la durata della cache mesh collegata.
3. Sessione D3D12 ripetibile, con e senza il timeout texture, controllando flicker, mip incompleti, asset assenti, rettangoli/poligoni e rimozione device.
4. Misurazione nella stessa scena di tempo di traduzione shader, hit/miss della shader cache, PSO creati/caricati, tempi DirectStorage, texture refresh, working set, private bytes/commit, hard faults, VRAM locale/non locale e latenza/coda del disco.

Finché questi controlli non vengono eseguiti, il branch è una proposta di codice da testare, non una build certificata per l'uso quotidiano.
